// Copyright © 2024-Present The Cloud Streams Authors
//
// Licensed under the Apache License, Version 2.0 (the "License"),
// you may not use this file except in compliance with the License.
// You may obtain a copy of the License at
// http://www.apache.org/licenses/LICENSE-2.0
//
// Unless required by applicable law or agreed to in writing, software
// distributed under the License is distributed on an "AS IS" BASIS,
// WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
// See the License for the specific language governing permissions and
// limitations under the License.

using CloudStreams.Core.Resources;
using CloudStreams.Core.Transports.Secrets;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace CloudStreams.Core.Transports.Authentication;

/// <summary>
/// Signs and verifies HTTP requests following the <see href="https://www.standardwebhooks.com/">Standard Webhooks</see> specification
/// </summary>
public static class WebhookSignature
{

    /// <summary>
    /// Gets the name of the header that conveys the unique identifier of a message, which remains the same when it is retried
    /// </summary>
    public const string IdHeader = "webhook-id";
    /// <summary>
    /// Gets the name of the header that conveys the time a message was sent at, in seconds since the Unix epoch
    /// </summary>
    public const string TimestampHeader = "webhook-timestamp";
    /// <summary>
    /// Gets the name of the header that conveys the signatures of a message, separated by spaces, each prefixed with its version
    /// </summary>
    public const string SignatureHeader = "webhook-signature";
    /// <summary>
    /// Gets the prefix of secrets, which is optional
    /// </summary>
    public const string SecretPrefix = "whsec_";
    /// <summary>
    /// Gets the version of the signatures, which are HMAC-SHA256 signatures
    /// </summary>
    public const string Version = "v1";
    /// <summary>
    /// Gets the minimum length, in bytes, of a secret
    /// </summary>
    public const int MinSecretLength = 24;
    /// <summary>
    /// Gets how far the timestamp of a message may be from the present, which bounds how long a captured message can be replayed
    /// </summary>
    public static readonly TimeSpan Tolerance = TimeSpan.FromMinutes(5);

    /// <summary>
    /// Gets the unique identifier of the delivery of the specified record by the specified subscription, which its retries, and the redeliveries of its dead letter,
    /// share, so that subscribers can tell duplicates apart
    /// </summary>
    /// <param name="namespace">The namespace of the subscription, if any</param>
    /// <param name="subscription">The name of the subscription</param>
    /// <param name="offset">The offset of the record, or of the first record of a batch</param>
    /// <param name="last">The offset of the last record of a batch, if the delivery is one</param>
    /// <returns>The unique identifier of the delivery, e.g. <c>default/orders/42</c></returns>
    public static string GetMessageId(string? @namespace, string subscription, ulong offset, ulong? last = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(subscription);
        var id = $"{(string.IsNullOrWhiteSpace(@namespace) ? "default" : @namespace)}/{subscription}/{offset.ToString(CultureInfo.InvariantCulture)}";
        return last.HasValue && last.Value != offset ? $"{id}-{last.Value.ToString(CultureInfo.InvariantCulture)}" : id;
    }

    /// <summary>
    /// Decodes the specified secret
    /// </summary>
    /// <param name="secret">The secret to decode: the base64 encoding of its bytes, optionally prefixed with <c>whsec_</c></param>
    /// <returns>The secret's bytes</returns>
    /// <exception cref="FormatException">The secret is not valid</exception>
    public static byte[] DecodeSecret(string secret)
    {
        if (string.IsNullOrWhiteSpace(secret)) throw new FormatException("A signing secret must not be empty");
        secret = secret.Trim();
        if (secret.StartsWith(SecretPrefix, StringComparison.Ordinal)) secret = secret[SecretPrefix.Length..];
        byte[] key;
        try { key = Convert.FromBase64String(secret); }
        catch (FormatException) { throw new FormatException($"A signing secret must be the base64 encoding of random bytes, optionally prefixed with '{SecretPrefix}'"); }
        if (key.Length < MinSecretLength) throw new FormatException($"A signing secret must be at least {MinSecretLength} bytes long, but is {key.Length}");
        return key;
    }

    /// <summary>
    /// Generates a new secret
    /// </summary>
    /// <returns>A new secret, prefixed with <c>whsec_</c></returns>
    public static string GenerateSecret() => SecretPrefix + Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));

    /// <summary>
    /// Signs the specified message
    /// </summary>
    /// <param name="keys">The keys to sign the message with, which yield one signature each</param>
    /// <param name="id">The unique identifier of the message</param>
    /// <param name="timestamp">The time the message is sent at, in seconds since the Unix epoch</param>
    /// <param name="body">The message's body</param>
    /// <returns>The value of the <c>webhook-signature</c> header</returns>
    public static string Sign(IEnumerable<byte[]> keys, string id, long timestamp, ReadOnlySpan<byte> body)
    {
        ArgumentNullException.ThrowIfNull(keys);
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        var content = GetSignedContent(id, timestamp, body);
        var signatures = new List<string>();
        foreach (var key in keys) signatures.Add($"{Version},{Convert.ToBase64String(HMACSHA256.HashData(key, content))}");
        if (signatures.Count == 0) throw new ArgumentException("At least one key is required to sign a message", nameof(keys));
        return string.Join(' ', signatures);
    }

    /// <summary>
    /// Verifies the specified message
    /// </summary>
    /// <param name="keys">The keys the message may be signed with</param>
    /// <param name="id">The value of the <c>webhook-id</c> header, if any</param>
    /// <param name="timestamp">The value of the <c>webhook-timestamp</c> header, if any</param>
    /// <param name="signature">The value of the <c>webhook-signature</c> header, if any</param>
    /// <param name="body">The message's body</param>
    /// <param name="now">The present</param>
    /// <param name="reason">Why the message could not be verified, if it could not</param>
    /// <returns>A boolean indicating whether or not one of the message's signatures has been made with one of the specified keys, at a time close enough to the present</returns>
    public static bool Verify(IEnumerable<byte[]> keys, string? id, string? timestamp, string? signature, ReadOnlySpan<byte> body, DateTimeOffset now, out string? reason)
    {
        ArgumentNullException.ThrowIfNull(keys);
        if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(timestamp) || string.IsNullOrWhiteSpace(signature))
        {
            reason = $"A signed request must have the '{IdHeader}', '{TimestampHeader}' and '{SignatureHeader}' headers";
            return false;
        }
        if (!long.TryParse(timestamp, NumberStyles.None, CultureInfo.InvariantCulture, out var seconds))
        {
            reason = $"The '{TimestampHeader}' header must be a number of seconds since the Unix epoch";
            return false;
        }
        var sentAt = DateTimeOffset.FromUnixTimeSeconds(Math.Clamp(seconds, 0, DateTimeOffset.MaxValue.ToUnixTimeSeconds()));
        if ((now - sentAt).Duration() > Tolerance)
        {
            reason = $"The '{TimestampHeader}' header is more than {Tolerance.TotalMinutes} minutes off";
            return false;
        }
        var content = GetSignedContent(id, seconds, body);
        var expected = keys.Select(key => HMACSHA256.HashData(key, content)).ToList();
        foreach (var candidate in signature.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var separator = candidate.IndexOf(',');
            if (separator < 0 || candidate[..separator] != Version) continue;
            var provided = new byte[HMACSHA256.HashSizeInBytes];
            if (!Convert.TryFromBase64String(candidate[(separator + 1)..], provided, out var written) || written != provided.Length) continue;
            if (expected.Any(e => CryptographicOperations.FixedTimeEquals(e, provided)))
            {
                reason = null;
                return true;
            }
        }
        reason = "The request's signature does not match";
        return false;
    }

    /// <summary>
    /// Resolves the keys of the specified signing policy: its secret, and its previous one, if any
    /// </summary>
    /// <param name="secrets">The service used to read secrets, if any</param>
    /// <param name="policy">The signing policy to resolve the keys of</param>
    /// <param name="namespace">The namespace whose secrets the policy refers to, if any</param>
    /// <param name="cancellationToken">A <see cref="CancellationToken"/></param>
    /// <returns>The keys of the signing policy, the current one first</returns>
    /// <exception cref="InvalidOperationException">The keys cannot be resolved</exception>
    public static async Task<IReadOnlyList<byte[]>> ResolveKeysAsync(ISecretStore? secrets, SigningPolicy policy, string? @namespace, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(policy);
        Secret? secret = null;
        if (policy.Use != null)
        {
            if (secrets == null) throw new InvalidOperationException("Signing secrets cannot be read here");
            secret = await secrets.GetAsync(policy.Use, @namespace, cancellationToken).ConfigureAwait(false);
        }
        var current = (secret == null ? policy.Secret : secret.Get("secret") ?? policy.Secret)
            ?? throw new InvalidOperationException(secret == null ? "A signing policy requires 'secret'" : $"The secret '{policy.Use}' has no 'secret', which signing requires");
        var previous = secret?.Get("previous") ?? policy.Previous;
        try
        {
            var keys = new List<byte[]>(2) { DecodeSecret(current) };
            if (!string.IsNullOrWhiteSpace(previous)) keys.Add(DecodeSecret(previous));
            return keys;
        }
        catch (FormatException ex) { throw new InvalidOperationException(policy.Use == null ? ex.Message : $"The secret '{policy.Use}' is not a valid signing secret: {ex.Message}", ex); }
    }

    static byte[] GetSignedContent(string id, long timestamp, ReadOnlySpan<byte> body)
    {
        var prefix = Encoding.UTF8.GetBytes($"{id}.{timestamp.ToString(CultureInfo.InvariantCulture)}.");
        var content = new byte[prefix.Length + body.Length];
        prefix.CopyTo(content, 0);
        body.CopyTo(content.AsSpan(prefix.Length));
        return content;
    }

}

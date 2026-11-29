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

using CloudStreams.Core.Transports.Authentication;
using CloudStreams.Core.Transports.Secrets;
using CloudStreams.Core.Transports.Services;
using System.Text;
using JsonSerializer = Neuroglia.Serialization.Json.JsonSerializer;
using YamlSerializer = Neuroglia.Serialization.Yaml.YamlSerializer;

namespace CloudStreams.UnitTests.Cases.Transports;

/// <summary>
/// Covers the signatures of deliveries, following the Standard Webhooks specification
/// </summary>
public class WebhookSignatureTests
{

    // the example of the Standard Webhooks specification, which its reference libraries are tested against
    const string SpecSecret = "whsec_MfKQ9r8GKYqrTwjUPD8ILPZIo2LaLaSw";
    const string SpecId = "msg_p5jXN8AQM9LWM0D4loKWxJek";
    const long SpecTimestamp = 1614265330;
    const string SpecBody = "{\"test\": 2432232314}";
    const string SpecSignature = "v1,g0hM9SsE+OTPJTGt/tmIKtSyZlE3uFJELVlNIOLJ1OE=";

    static readonly DateTimeOffset SpecTime = DateTimeOffset.FromUnixTimeSeconds(SpecTimestamp);

    static byte[] Key(string secret = SpecSecret) => WebhookSignature.DecodeSecret(secret);

    sealed class FixedTimeProvider(DateTimeOffset now)
        : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    sealed class RecordingHandler
        : HttpMessageHandler
    {
        public List<(HttpRequestMessage Request, byte[] Body)> Requests { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            this.Requests.Add((request, await request.Content!.ReadAsByteArrayAsync(cancellationToken)));
            return new HttpResponseMessage(HttpStatusCode.NoContent);
        }
    }

    static CloudEvent Event() => new()
    {
        Id = "1",
        SpecVersion = CloudEventSpecVersion.V1.Version,
        Source = new("https://orders.example.com"),
        Type = "order.placed",
        DataContentType = "application/json",
        Data = new Dictionary<string, object>() { ["total"] = 42 }
    };

    static string Header(HttpRequestMessage request, string name) => request.Headers.GetValues(name).Single();

    [Fact]
    public void A_Message_Should_Be_Signed_As_The_Specification_Does()
    {
        Assert.Equal(SpecSignature, WebhookSignature.Sign([Key()], SpecId, SpecTimestamp, Encoding.UTF8.GetBytes(SpecBody)));
    }

    [Fact]
    public void A_Secret_Should_Be_Decoded_With_Or_Without_Its_Prefix()
    {
        Assert.Equal(Key(), WebhookSignature.DecodeSecret(SpecSecret["whsec_".Length..]));
        Assert.Equal(32, WebhookSignature.DecodeSecret(WebhookSignature.GenerateSecret()).Length);
    }

    [Theory]
    [InlineData("")]
    [InlineData("whsec_not base64!")]
    [InlineData("whsec_c2hvcnQ=")]
    public void An_Invalid_Secret_Should_Be_Refused(string secret)
    {
        Assert.Throws<FormatException>(() => WebhookSignature.DecodeSecret(secret));
    }

    [Fact]
    public void A_Signed_Message_Should_Be_Verified()
    {
        // act
        var verified = WebhookSignature.Verify([Key()], SpecId, SpecTimestamp.ToString(), SpecSignature, Encoding.UTF8.GetBytes(SpecBody), SpecTime.AddMinutes(4), out var reason);

        // assert
        Assert.True(verified, reason);
    }

    [Fact]
    public void A_Message_Signed_With_Several_Keys_Should_Be_Verified_With_Any_Of_Them()
    {
        // arrange - the previous secret is still used, while the new one is being rolled out
        var current = WebhookSignature.DecodeSecret(WebhookSignature.GenerateSecret());
        var signature = WebhookSignature.Sign([current, Key()], SpecId, SpecTimestamp, Encoding.UTF8.GetBytes(SpecBody));

        // act & assert
        Assert.Equal(2, signature.Split(' ').Length);
        Assert.EndsWith(SpecSignature, signature);
        Assert.True(WebhookSignature.Verify([Key()], SpecId, SpecTimestamp.ToString(), signature, Encoding.UTF8.GetBytes(SpecBody), SpecTime, out _));
        Assert.True(WebhookSignature.Verify([current], SpecId, SpecTimestamp.ToString(), signature, Encoding.UTF8.GetBytes(SpecBody), SpecTime, out _));
    }

    public static TheoryData<string, string?, string?, string?, string, int> TamperedMessages => new()
    {
        { "a tampered body", SpecId, SpecTimestamp.ToString(), SpecSignature, "{\"test\": 2432232315}", 0 },
        { "a tampered id", "msg_other", SpecTimestamp.ToString(), SpecSignature, SpecBody, 0 },
        { "a tampered timestamp", SpecId, (SpecTimestamp + 1).ToString(), SpecSignature, SpecBody, 0 },
        { "a stale timestamp", SpecId, SpecTimestamp.ToString(), SpecSignature, SpecBody, 6 },
        { "a timestamp from the future", SpecId, SpecTimestamp.ToString(), SpecSignature, SpecBody, -6 },
        { "a missing signature", SpecId, SpecTimestamp.ToString(), null, SpecBody, 0 },
        { "a missing id", null, SpecTimestamp.ToString(), SpecSignature, SpecBody, 0 },
        { "a malformed timestamp", SpecId, "yesterday", SpecSignature, SpecBody, 0 },
        { "an unknown version", SpecId, SpecTimestamp.ToString(), SpecSignature.Replace("v1,", "v1a,"), SpecBody, 0 },
        { "a malformed signature", SpecId, SpecTimestamp.ToString(), "v1,not base64!", SpecBody, 0 }
    };

    [Theory]
    [MemberData(nameof(TamperedMessages))]
    public void A_Message_That_Has_Not_Been_Signed_Recently_With_The_Key_Should_Not_Be_Verified(string description, string? id, string? timestamp, string? signature, string body, int minutesLater)
    {
        // act
        var verified = WebhookSignature.Verify([Key()], id, timestamp, signature, Encoding.UTF8.GetBytes(body), SpecTime.AddMinutes(minutesLater), out var reason);

        // assert
        Assert.False(verified, description);
        Assert.NotNull(reason);
    }

    [Fact]
    public void A_Delivery_Should_Be_Identified_By_Its_Subscription_And_Offset()
    {
        Assert.Equal("default/orders/42", WebhookSignature.GetMessageId(null, "orders", 42));
        Assert.Equal("tenant-a/orders/42-45", WebhookSignature.GetMessageId("tenant-a", "orders", 42, 45));
        Assert.Equal("tenant-a/orders/42", WebhookSignature.GetMessageId("tenant-a", "orders", 42, 42));
    }

    [Fact]
    public async Task A_Delivery_To_An_Endpoint_That_Signs_Should_Be_Signed_Over_The_Bytes_Sent()
    {
        // arrange
        var handler = new RecordingHandler();
        var secrets = Substitute.For<ISecretStore>();
        var rotated = WebhookSignature.GenerateSecret();
        secrets.GetAsync(Arg.Is<SecretReference>(r => r!.Name == "orders-webhook"), "tenant-a", Arg.Any<CancellationToken>()).Returns(new Secret(new Dictionary<string, string>() { ["secret"] = rotated, ["previous"] = SpecSecret }));
        var client = new CloudEventDeliveryClient(new HttpClient(handler), secrets: secrets, timeProvider: new FixedTimeProvider(SpecTime));
        var endpoint = new Endpoint(new Uri("https://orders.example.com/events")) { Signing = new() { Use = new("orders-webhook") } };

        // act
        await client.SendAsync(new(endpoint, null, "tenant-a"), Event(), [new(WebhookSignature.IdHeader, "tenant-a/orders/7")], "The server", default);

        // assert - the request carries one signature per secret, which the subscriber verifies with either of them
        var (request, body) = Assert.Single(handler.Requests);
        Assert.Equal("tenant-a/orders/7", Header(request, WebhookSignature.IdHeader));
        Assert.Equal(SpecTimestamp.ToString(), Header(request, WebhookSignature.TimestampHeader));
        var signature = Header(request, WebhookSignature.SignatureHeader);
        Assert.Equal(2, signature.Split(' ').Length);
        Assert.True(WebhookSignature.Verify([WebhookSignature.DecodeSecret(rotated)], "tenant-a/orders/7", SpecTimestamp.ToString(), signature, body, SpecTime, out var reason), reason);
        Assert.True(WebhookSignature.Verify([Key()], "tenant-a/orders/7", SpecTimestamp.ToString(), signature, body, SpecTime, out reason), reason);
    }

    [Fact]
    public async Task A_Delivery_To_An_Endpoint_That_Does_Not_Sign_Should_Not_Be_Signed()
    {
        // arrange
        var handler = new RecordingHandler();
        var client = new CloudEventDeliveryClient(new HttpClient(handler));

        // act
        await client.SendBatchAsync(new(new Endpoint(new Uri("https://orders.example.com/events")), null), [Event()], [new(WebhookSignature.IdHeader, "default/orders/7-9")], "The server", default);

        // assert - the id still tells duplicates apart
        var (request, _) = Assert.Single(handler.Requests);
        Assert.Equal("default/orders/7-9", Header(request, WebhookSignature.IdHeader));
        Assert.False(request.Headers.Contains(WebhookSignature.SignatureHeader));
        Assert.False(request.Headers.Contains(WebhookSignature.TimestampHeader));
    }

    [Fact]
    public async Task A_Signing_Secret_That_Cannot_Be_Read_Should_Be_Reported_As_A_Retryable_Delivery_Failure()
    {
        // arrange
        var handler = new RecordingHandler();
        var secrets = Substitute.For<ISecretStore>();
        secrets.GetAsync(Arg.Any<SecretReference>(), Arg.Any<string?>(), Arg.Any<CancellationToken>()).Returns(new Secret(new Dictionary<string, string>() { ["previous"] = SpecSecret }));
        var client = new CloudEventDeliveryClient(new HttpClient(handler), secrets: secrets);
        var endpoint = new Endpoint(new Uri("https://orders.example.com/events")) { Signing = new() { Use = new("orders-webhook") } };

        // act
        var ex = await Assert.ThrowsAsync<HttpRequestException>(() => client.SendAsync(new(endpoint, null), Event(), [], "The server", default));

        // assert - nothing unsigned is sent
        Assert.Null(ex.StatusCode);
        Assert.Contains("has no 'secret'", ex.Message);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public void An_Endpoint_That_Signs_Should_Be_Serialized_As_An_Object()
    {
        // arrange
        var endpoint = new Endpoint(new Uri("https://orders.example.com/events")) { Signing = new() { Use = new("orders-webhook") } };

        // act
        var json = JsonSerializer.Default.SerializeToText(endpoint);
        var fromJson = JsonSerializer.Default.Deserialize<Endpoint>(json)!;
        var fromYaml = YamlSerializer.Default.Deserialize<Endpoint>(YamlSerializer.Default.SerializeToText(endpoint))!;

        // assert
        Assert.Contains("\"signing\"", json);
        Assert.Equal("orders-webhook", fromJson.Signing?.Use?.Name);
        Assert.Equal("orders-webhook", fromYaml.Signing?.Use?.Name);
        Assert.Equal(endpoint.Uri, fromYaml.Uri);
    }

}

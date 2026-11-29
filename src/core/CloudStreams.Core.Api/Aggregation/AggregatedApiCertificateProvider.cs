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

using CloudStreams.Core.Api.Configuration;
using System.Security.Cryptography.X509Certificates;

namespace CloudStreams.Core.Api.Aggregation;

/// <summary>
/// Provides the serving certificate of the aggregated API, read from PEM files, e.g. those of a mounted secret, and read again when they change, so that a rotated
/// certificate is served without restarting
/// </summary>
/// <param name="options">The options of the aggregated API</param>
/// <param name="timeProvider">The service used to tell the time</param>
/// <param name="logger">The service used to perform logging</param>
public class AggregatedApiCertificateProvider(AggregatedApiOptions options, TimeProvider timeProvider, ILogger logger)
{

    readonly Lock _lock = new();
    X509Certificate2? _certificate;
    string? _pem;
    DateTimeOffset _checkedAt = DateTimeOffset.MinValue;

    /// <summary>
    /// Gets the serving certificate, if its files can be read
    /// </summary>
    /// <returns>The serving certificate, or null if it isn't available yet, e.g. because it hasn't been issued yet</returns>
    public virtual X509Certificate2? GetCertificate()
    {
        var now = timeProvider.GetUtcNow();
        lock (this._lock)
        {
            if (this._certificate != null && now - this._checkedAt < options.RefreshInterval) return this._certificate;
            this._checkedAt = now;
            try
            {
                if (!File.Exists(options.CertificateFile) || !File.Exists(options.KeyFile)) return this._certificate;
                var pem = File.ReadAllText(options.CertificateFile) + File.ReadAllText(options.KeyFile);
                if (pem == this._pem && this._certificate != null) return this._certificate;
                using var loaded = X509Certificate2.CreateFromPem(File.ReadAllText(options.CertificateFile), File.ReadAllText(options.KeyFile));
                // a certificate whose key is ephemeral can't be served by SslStream on every platform: it is exported and loaded again with its key
                this._certificate = X509CertificateLoader.LoadPkcs12(loaded.Export(X509ContentType.Pkcs12), null);
                this._pem = pem;
                logger.LogInformation("Serving the aggregated API with the certificate '{subject}', valid until {notAfter}", this._certificate.Subject, this._certificate.NotAfter);
            }
            catch (Exception ex)
            {
                // the files of a secret are swapped at once, but may be read while being swapped: the previous certificate is served until the next check
                logger.LogWarning(ex, "Failed to read the serving certificate of the aggregated API from '{certificate}' and '{key}'", options.CertificateFile, options.KeyFile);
            }
            return this._certificate;
        }
    }

}

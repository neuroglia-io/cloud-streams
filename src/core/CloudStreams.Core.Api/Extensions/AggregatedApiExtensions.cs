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

using CloudStreams.Core.Api.Aggregation;
using CloudStreams.Core.Api.Configuration;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.AspNetCore.Server.Kestrel.Https;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using System.Text.RegularExpressions;

namespace CloudStreams.Core.Api;

/// <summary>
/// Defines extensions used to serve the aggregated API, through which the Kubernetes API server serves the operations of subscriptions that aren't plain verbs
/// </summary>
public static partial class AggregatedApiExtensions
{

    /// <summary>
    /// Registers the services of the aggregated API and listens on its port over HTTPS, if it is enabled
    /// </summary>
    /// <param name="builder">The <see cref="WebApplicationBuilder"/> to configure</param>
    /// <returns>The configured <see cref="WebApplicationBuilder"/></returns>
    /// <remarks>
    /// Kestrel stops listening on the addresses of <c>ASPNETCORE_URLS</c> and <c>ASPNETCORE_HTTP_PORTS</c> once an endpoint is configured in code: they are therefore
    /// listened on explicitly, besides the port of the aggregated API
    /// </remarks>
    public static WebApplicationBuilder AddCloudStreamsAggregatedApi(this WebApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        var section = builder.Configuration.GetSection(AggregatedApiOptions.ConfigurationSection);
        builder.Services.Configure<AggregatedApiOptions>(section);
        var options = new AggregatedApiOptions();
        section.Bind(options);
        if (!options.Enabled) return builder;
        var store = new ResourceStoreOptions();
        builder.Configuration.GetSection(ResourceStoreOptions.ConfigurationSection).Bind(store);
        if (!store.UsesKubernetes) throw new InvalidOperationException($"The aggregated API ('{AggregatedApiOptions.ConfigurationSection}:Enabled') is only served in Kubernetes mode, whose resources are those it serves the subresources of");
        var addresses = GetHttpAddresses(builder.Configuration);
        if (addresses.Any(a => a.Port == options.Port)) throw new InvalidOperationException($"The port of the aggregated API, {options.Port}, is also an HTTP port of the application: set '{AggregatedApiOptions.ConfigurationSection}:Port' to another one");
        builder.Services.TryAddSingleton(TimeProvider.System);
        builder.Services.TryAddSingleton<IFrontProxyAuthenticator, FrontProxyAuthenticator>();
        builder.Services.TryAddSingleton<IAccessReviewer, SubjectAccessReviewer>();
        builder.Services.TryAddSingleton<AggregatedApiHandler>();
        builder.WebHost.ConfigureKestrel(kestrel =>
        {
            var certificates = new AggregatedApiCertificateProvider(options, TimeProvider.System, kestrel.ApplicationServices.GetRequiredService<ILoggerFactory>().CreateLogger<AggregatedApiCertificateProvider>());
            foreach (var address in addresses) address.Listen(kestrel);
            kestrel.ListenAnyIP(options.Port, listen => listen.UseHttps(https =>
            {
                https.ServerCertificateSelector = (_, _) => certificates.GetCertificate();
                // the client certificate is only verified against the request header CA of the Kubernetes API server, which the default validation doesn't know
                https.ClientCertificateMode = ClientCertificateMode.AllowCertificate;
                https.AllowAnyClientCertificate();
            }));
        });
        return builder;
    }

    /// <summary>
    /// Serves the aggregated API on its port, if it is enabled. Every request on that port is served by the aggregated API, and none other is
    /// </summary>
    /// <param name="app">The <see cref="IApplicationBuilder"/> to configure</param>
    /// <returns>The configured <see cref="IApplicationBuilder"/></returns>
    /// <remarks>Must be added before the middlewares that serve the management API, the dashboard and the endpoints</remarks>
    public static IApplicationBuilder UseCloudStreamsAggregatedApi(this IApplicationBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);
        var options = app.ApplicationServices.GetRequiredService<IOptions<AggregatedApiOptions>>().Value;
        if (!options.Enabled) return app;
        var handler = app.ApplicationServices.GetRequiredService<AggregatedApiHandler>();
        return app.Use(async (context, next) =>
        {
            if (context.Connection.LocalPort == options.Port) await handler.HandleAsync(context).ConfigureAwait(false);
            else await next(context).ConfigureAwait(false);
        });
    }

    /// <summary>
    /// Gets the HTTP addresses the application is configured to listen on, by <c>ASPNETCORE_URLS</c> or <c>ASPNETCORE_HTTP_PORTS</c>
    /// </summary>
    /// <param name="configuration">The configuration of the application</param>
    /// <returns>The HTTP addresses to listen on</returns>
    public static IReadOnlyList<HttpAddress> GetHttpAddresses(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        static IEnumerable<string> Split(string? value) => (value ?? string.Empty).Split([';', ','], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var urls = Split(configuration["urls"]).ToList();
        if (urls.Count > 0)
        {
            return [.. urls.Select(url =>
            {
                var match = UrlPattern().Match(url);
                if (!match.Success) throw new InvalidOperationException($"The address '{url}' can't be listened on besides the aggregated API: only 'http://<host>:<port>' addresses can");
                return new HttpAddress(match.Groups["host"].Value, int.Parse(match.Groups["port"].Value, System.Globalization.CultureInfo.InvariantCulture));
            })];
        }
        var ports = Split(configuration["http_ports"]).Select(p => new HttpAddress("*", int.Parse(p, System.Globalization.CultureInfo.InvariantCulture))).ToList();
        return ports.Count > 0 ? ports : [new HttpAddress("localhost", 5000)];
    }

    [GeneratedRegex(@"^http://(?<host>\[[^\]]+\]|[^:/]+):(?<port>\d+)/?$", RegexOptions.IgnoreCase)]
    private static partial Regex UrlPattern();

}

/// <summary>
/// Represents an HTTP address the application listens on
/// </summary>
/// <param name="Host">The host to listen on: <c>*</c>, <c>+</c> or <c>0.0.0.0</c> for any, <c>localhost</c>, or an IP address</param>
/// <param name="Port">The port to listen on</param>
public sealed record HttpAddress(string Host, int Port)
{

    /// <summary>
    /// Listens on the address
    /// </summary>
    /// <param name="kestrel">The options of Kestrel to configure</param>
    public void Listen(KestrelServerOptions kestrel)
    {
        ArgumentNullException.ThrowIfNull(kestrel);
        var host = this.Host.Trim('[', ']');
        if (host is "*" or "+" or "0.0.0.0" or "::") kestrel.ListenAnyIP(this.Port);
        else if (string.Equals(host, "localhost", StringComparison.OrdinalIgnoreCase)) kestrel.ListenLocalhost(this.Port);
        else if (IPAddress.TryParse(host, out var address)) kestrel.Listen(address, this.Port);
        else kestrel.ListenAnyIP(this.Port);
    }

}

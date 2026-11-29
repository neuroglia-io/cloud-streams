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

namespace CloudStreams.Core.Api.Configuration;

/// <summary>
/// Represents the options used to configure the aggregated API, through which the Kubernetes API server serves the operations of subscriptions that aren't plain
/// verbs, e.g. skipping an event, authorized by Kubernetes RBAC
/// </summary>
/// <remarks>
/// The aggregated API is served over HTTPS on a port of its own, to the Kubernetes API server only: it authenticates the API server by its front-proxy client
/// certificate, trusts the user it says the request comes from, and asks the API server whether that user may perform the request with a SubjectAccessReview.
/// It is only available in Kubernetes mode
/// </remarks>
public class AggregatedApiOptions
{

    /// <summary>
    /// Gets the name of the configuration section the options are bound to
    /// </summary>
    public const string ConfigurationSection = "CloudStreams:AggregatedApi";

    /// <summary>
    /// Gets/sets a boolean indicating whether or not the aggregated API is served. Defaults to false
    /// </summary>
    public virtual bool Enabled { get; set; }

    /// <summary>
    /// Gets/sets the port the aggregated API is served on, over HTTPS. Defaults to 8443
    /// </summary>
    public virtual int Port { get; set; } = 8443;

    /// <summary>
    /// Gets/sets the path to the PEM file of the serving certificate, which is reloaded when it changes. Defaults to <c>/var/run/cloud-streams/aggregated-api/tls.crt</c>
    /// </summary>
    public virtual string CertificateFile { get; set; } = "/var/run/cloud-streams/aggregated-api/tls.crt";

    /// <summary>
    /// Gets/sets the path to the PEM file of the serving certificate's private key. Defaults to <c>/var/run/cloud-streams/aggregated-api/tls.key</c>
    /// </summary>
    public virtual string KeyFile { get; set; } = "/var/run/cloud-streams/aggregated-api/tls.key";

    /// <summary>
    /// Gets/sets the namespace of the ConfigMap that describes how the Kubernetes API server authenticates to aggregated APIs. Defaults to <c>kube-system</c>
    /// </summary>
    public virtual string AuthenticationConfigMapNamespace { get; set; } = "kube-system";

    /// <summary>
    /// Gets/sets the name of the ConfigMap that describes how the Kubernetes API server authenticates to aggregated APIs. Defaults to
    /// <c>extension-apiserver-authentication</c>
    /// </summary>
    public virtual string AuthenticationConfigMapName { get; set; } = "extension-apiserver-authentication";

    /// <summary>
    /// Gets/sets how long the authentication configuration, and the serving certificate, are cached before being read again. Defaults to 1 minute
    /// </summary>
    public virtual TimeSpan RefreshInterval { get; set; } = TimeSpan.FromMinutes(1);

}

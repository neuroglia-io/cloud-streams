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

namespace CloudStreams.Operator.Configuration;

/// <summary>
/// Represents the options of the certificates of the aggregated API the API serves, which the operator issues with the CA of its admission webhook, when it manages
/// its certificates
/// </summary>
public class AggregatedApiCertificateOptions
{

    /// <summary>
    /// Gets/sets a boolean indicating whether or not the API serves the aggregated API, whose certificates the operator then issues
    /// </summary>
    public virtual bool Enabled { get; set; }

    /// <summary>
    /// Gets/sets the name of the service of the API, in the operator's namespace, which the API server calls the aggregated API with, and which the serving
    /// certificate is issued for
    /// </summary>
    public virtual string ServiceName { get; set; } = "cloud-streams-api";

    /// <summary>
    /// Gets/sets the name of the secret of the operator's namespace that holds the serving certificate of the aggregated API: 'tls.crt', 'tls.key' and 'ca.crt'
    /// </summary>
    public virtual string CertificateSecret { get; set; } = "cloud-streams-api-tls";

    /// <summary>
    /// Gets/sets the name of the APIService whose CA bundle the operator sets
    /// </summary>
    public virtual string ApiServiceName { get; set; } = "v1.subresources.cloud-streams.io";

}

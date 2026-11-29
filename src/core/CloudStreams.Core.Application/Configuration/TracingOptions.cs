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

namespace CloudStreams.Core.Application.Configuration;

/// <summary>
/// Represents the options used to link the traces of cloud events to the tracing backend their spans are exported to
/// </summary>
public class TracingOptions
{

    /// <summary>
    /// Gets the name of the configuration section the options are bound to
    /// </summary>
    public const string ConfigurationSection = "CloudStreams:Tracing";

    /// <summary>
    /// Gets the placeholder of the identifier of the trace in <see cref="TraceUri"/>
    /// </summary>
    public const string TraceIdPlaceholder = "{traceId}";

    /// <summary>
    /// Gets/sets the template of the address of a trace in the tracing backend, in which <c>{traceId}</c> is replaced by the identifier of the trace, e.g.
    /// <c>https://jaeger.example.com/trace/{traceId}</c>, if any
    /// </summary>
    public virtual string? TraceUri { get; set; }

    /// <summary>
    /// Gets the address of the specified trace in the tracing backend
    /// </summary>
    /// <param name="traceId">The identifier of the trace</param>
    /// <returns>The address of the trace, or null if no backend is configured, or the trace is unknown</returns>
    public virtual Uri? GetTraceUri(string? traceId)
    {
        if (string.IsNullOrWhiteSpace(this.TraceUri) || string.IsNullOrWhiteSpace(traceId) || !this.TraceUri.Contains(TraceIdPlaceholder, StringComparison.Ordinal)) return null;
        return Uri.TryCreate(this.TraceUri.Replace(TraceIdPlaceholder, Uri.EscapeDataString(traceId), StringComparison.Ordinal), UriKind.Absolute, out var uri) ? uri : null;
    }

}

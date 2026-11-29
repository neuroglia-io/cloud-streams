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

using CloudStreams.Kubectl.Commands;
using System.Text;

namespace CloudStreams.UnitTests.Services;

/// <summary>
/// Represents an <see cref="HttpMessageHandler"/> that stands for the Kubernetes API server in the tests of the kubectl plugin: it answers scripted responses by method and path, and records the requests it receives
/// </summary>
public sealed class KubernetesApiStub
    : HttpMessageHandler
{

    readonly Dictionary<string, (HttpStatusCode Status, string Body)> responses = new(StringComparer.Ordinal);
    readonly List<RecordedRequest> requests = [];
    readonly Lock @lock = new();

    /// <summary>
    /// Gets the base address of the stubbed API server
    /// </summary>
    public static Uri BaseUri { get; } = new("https://cluster.test:6443/");

    /// <summary>
    /// Gets the requests received so far, in order
    /// </summary>
    public IReadOnlyList<RecordedRequest> Requests { get { lock (this.@lock) return [.. this.requests]; } }

    /// <summary>
    /// Scripts the response to the requests with the specified method and path
    /// </summary>
    /// <param name="method">The HTTP method of the requests</param>
    /// <param name="pathAndQuery">The path, and query if any, of the requests</param>
    /// <param name="status">The status code of the response</param>
    /// <param name="body">The JSON body of the response</param>
    /// <returns>The <see cref="KubernetesApiStub"/>, for chaining</returns>
    public KubernetesApiStub On(HttpMethod method, string pathAndQuery, HttpStatusCode status, string body)
    {
        this.responses[$"{method.Method} {pathAndQuery}"] = (status, body);
        return this;
    }

    /// <summary>
    /// Creates a <see cref="CommandEnvironment"/> whose connections go through the stub, and whose output is captured
    /// </summary>
    /// <param name="output">The writer the standard output is captured into</param>
    /// <param name="error">The writer the standard error is captured into</param>
    /// <param name="now">The current time, if it matters</param>
    /// <returns>A new <see cref="CommandEnvironment"/></returns>
    public CommandEnvironment CreateEnvironment(StringWriter output, StringWriter error, DateTimeOffset? now = null) => new()
    {
        Out = output,
        Error = error,
        In = new StringReader(string.Empty),
        IsInteractive = false,
        ConnectionFactory = (_, _) => new CloudStreams.Kubectl.Services.KubernetesConnection(new HttpClient(this, disposeHandler: false), BaseUri, "default"),
        TimeProvider = new FixedTimeProvider(now ?? DateTimeOffset.UtcNow)
    };

    /// <inheritdoc/>
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var body = request.Content == null ? null : await request.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        var pathAndQuery = request.RequestUri!.PathAndQuery;
        lock (this.@lock) this.requests.Add(new(request.Method, pathAndQuery, body, request.Content?.Headers.ContentType?.MediaType));
        if (!this.responses.TryGetValue($"{request.Method.Method} {pathAndQuery}", out var response))
        {
            response = (HttpStatusCode.NotFound, """{"kind":"Status","apiVersion":"v1","metadata":{},"status":"Failure","message":"the server could not find the requested resource","reason":"NotFound","details":{},"code":404}""");
        }
        return new HttpResponseMessage(response.Status) { Content = new StringContent(response.Body, Encoding.UTF8, "application/json") };
    }

    /// <summary>
    /// Describes a request received by the <see cref="KubernetesApiStub"/>
    /// </summary>
    /// <param name="Method">The HTTP method of the request</param>
    /// <param name="PathAndQuery">The path and query of the request</param>
    /// <param name="Body">The body of the request, if any</param>
    /// <param name="ContentType">The media type of the body of the request, if any</param>
    public sealed record RecordedRequest(HttpMethod Method, string PathAndQuery, string? Body, string? ContentType);

    sealed class FixedTimeProvider(DateTimeOffset now)
        : TimeProvider
    {

        public override DateTimeOffset GetUtcNow() => now;

    }

}

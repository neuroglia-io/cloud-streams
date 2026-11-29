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

namespace CloudStreams.UnitTests.Cases.Kubectl;

using CloudStreams.Kubectl.Commands;
using System.Text.Json.Nodes;

/// <summary>
/// Defines helpers to run the commands of the kubectl plugin against a <see cref="KubernetesApiStub"/>, and to build sample payloads
/// </summary>
internal static class KubectlTestHelper
{

    /// <summary>
    /// Gets the path of the subscriptions of the default namespace
    /// </summary>
    public const string SubscriptionsPath = "/apis/cloud-streams.io/v1/namespaces/default/subscriptions";

    /// <summary>
    /// Gets the path of the subscription subresources of the default namespace
    /// </summary>
    public const string SubresourcesPath = "/apis/subresources.cloud-streams.io/v1/namespaces/default/subscriptions";

    /// <summary>
    /// Runs the plugin with the specified arguments
    /// </summary>
    /// <param name="stub">The stub of the Kubernetes API server</param>
    /// <param name="now">The current time</param>
    /// <param name="args">The arguments of the command line</param>
    /// <returns>The exit code, the standard output and the standard error</returns>
    public static async Task<(int ExitCode, string Output, string Error)> RunAsync(KubernetesApiStub stub, DateTimeOffset now, params string[] args)
    {
        using var output = new StringWriter();
        using var error = new StringWriter();
        var exitCode = await new CloudStreamsRootCommand(stub.CreateEnvironment(output, error, now)).InvokeAsync(args);
        return (exitCode, output.ToString().ReplaceLineEndings("\n"), error.ToString().ReplaceLineEndings("\n"));
    }

    /// <summary>
    /// Runs the plugin with the specified arguments
    /// </summary>
    /// <param name="stub">The stub of the Kubernetes API server</param>
    /// <param name="args">The arguments of the command line</param>
    /// <returns>The exit code, the standard output and the standard error</returns>
    public static Task<(int ExitCode, string Output, string Error)> RunAsync(KubernetesApiStub stub, params string[] args) => RunAsync(stub, DateTimeOffset.UtcNow, args);

    /// <summary>
    /// Builds a sample <c>Subscription</c> custom resource
    /// </summary>
    /// <param name="name">The name of the subscription</param>
    /// <param name="namespace">The namespace of the subscription</param>
    /// <param name="createdAt">The time the subscription was created at</param>
    /// <param name="phase">The phase of the subscription</param>
    /// <param name="subscriberState">The state of the subscriber</param>
    /// <param name="ackedOffset">The acknowledged offset of the subscription, if any</param>
    /// <param name="faultedOffset">The offset the subscription faulted on, if any</param>
    /// <returns>A new <see cref="JsonObject"/></returns>
    public static JsonObject Subscription(string name, string @namespace, DateTimeOffset createdAt, string phase = "active", string subscriberState = "reachable", ulong? ackedOffset = null, ulong? faultedOffset = null)
    {
        var stream = new JsonObject();
        if (ackedOffset.HasValue) stream["ackedOffset"] = ackedOffset.Value;
        if (faultedOffset.HasValue)
        {
            stream["faultedOffset"] = faultedOffset.Value;
            stream["fault"] = new JsonObject { ["type"] = "https://cloud-streams.io/errors/delivery-failed", ["title"] = "Delivery Failed", ["status"] = 500, ["detail"] = "The subscriber responded with 500" };
        }
        return new JsonObject
        {
            ["apiVersion"] = "cloud-streams.io/v1",
            ["kind"] = "Subscription",
            ["metadata"] = new JsonObject
            {
                ["name"] = name,
                ["namespace"] = @namespace,
                ["uid"] = $"uid-{name}",
                ["creationTimestamp"] = createdAt.ToString("yyyy-MM-ddTHH:mm:ssZ")
            },
            ["spec"] = new JsonObject
            {
                ["subscriber"] = new JsonObject { ["endpoint"] = $"https://{name}.example.com/events" }
            },
            ["status"] = new JsonObject
            {
                ["phase"] = phase,
                ["subscriber"] = new JsonObject { ["state"] = subscriberState },
                ["stream"] = stream
            }
        };
    }

    /// <summary>
    /// Builds a sample health of a subscription, as returned by its <c>health</c> subresource
    /// </summary>
    /// <param name="name">The name of the subscription</param>
    /// <param name="lag">The lag of the subscription</param>
    /// <returns>A new <see cref="JsonObject"/></returns>
    public static JsonObject Health(string name, ulong lag) => new()
    {
        ["name"] = name,
        ["namespace"] = "default",
        ["phase"] = "active",
        ["ackedOffset"] = 10,
        ["partitionLength"] = 10 + lag,
        ["lag"] = lag,
        ["subscriberState"] = "reachable"
    };

    /// <summary>
    /// Builds a Kubernetes <c>Status</c> describing a failure
    /// </summary>
    /// <param name="code">The HTTP status code of the failure</param>
    /// <param name="reason">The reason of the failure</param>
    /// <param name="message">The message of the failure</param>
    /// <returns>The JSON of the <c>Status</c></returns>
    public static string Status(int code, string reason, string message) => new JsonObject
    {
        ["kind"] = "Status",
        ["apiVersion"] = "v1",
        ["metadata"] = new JsonObject(),
        ["status"] = "Failure",
        ["message"] = message,
        ["reason"] = reason,
        ["code"] = code
    }.ToJsonString();

}

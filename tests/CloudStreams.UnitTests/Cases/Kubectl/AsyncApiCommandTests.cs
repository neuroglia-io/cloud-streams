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

/// <summary>
/// Covers the <c>asyncapi</c> command, which writes the AsyncAPI document of a namespace, as YAML by default
/// </summary>
public class AsyncApiCommandTests
{

    const string Path = "/apis/subresources.cloud-streams.io/v1/namespaces/default/asyncapi";

    const string Document = """{"asyncapi":"3.0.0","info":{"title":"Cloud Streams — default","version":"0.96.0"},"channels":{"gateway-orders-publish":{"address":"/api/events/pub","servers":[{"$ref":"#/servers/gateway-orders"}]}}}""";

    [Fact]
    public async Task The_Document_Should_Be_Written_As_Yaml_By_Default()
    {
        // arrange
        var stub = new KubernetesApiStub().On(HttpMethod.Get, Path, HttpStatusCode.OK, Document);

        // act
        var (exitCode, output, error) = await KubectlTestHelper.RunAsync(stub, "asyncapi");

        // assert
        Assert.Equal(0, exitCode);
        Assert.Empty(error);
        Assert.Contains("asyncapi: 3.0.0", output);
        Assert.Contains("#/servers/gateway-orders", output);
        Assert.Equal(Path, stub.Requests[^1].PathAndQuery);
    }

    [Fact]
    public async Task The_Document_Of_A_Gateway_Should_Be_Written_As_Json_When_Asked_For()
    {
        // arrange
        var stub = new KubernetesApiStub().On(HttpMethod.Get, $"{Path}?gateway=orders", HttpStatusCode.OK, Document);

        // act
        var (exitCode, output, error) = await KubectlTestHelper.RunAsync(stub, "asyncapi", "--gateway", "orders", "-o", "json");

        // assert
        Assert.Equal(0, exitCode);
        Assert.Empty(error);
        Assert.Equal("3.0.0", System.Text.Json.Nodes.JsonNode.Parse(output)!["asyncapi"]!.GetValue<string>());
    }

}

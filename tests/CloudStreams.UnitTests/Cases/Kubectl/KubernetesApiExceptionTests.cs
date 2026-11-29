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

using CloudStreams.Kubectl.Services;

/// <summary>
/// Covers the parsing of the Kubernetes <c>Status</c> objects that describe the failures of the API server, and how the plugin reports them
/// </summary>
public class KubernetesApiExceptionTests
{

    [Fact]
    public void A_Status_Should_Be_Parsed_Into_Its_Message_And_Reason()
    {
        // arrange
        var body = KubectlTestHelper.Status(409, "Conflict", "the offset 41 is not the faulted offset of the subscription, 42");

        // act
        var exception = KubernetesApiException.FromResponse(HttpStatusCode.Conflict, body);

        // assert
        Assert.Equal("the offset 41 is not the faulted offset of the subscription, 42", exception.Message);
        Assert.Equal("Conflict", exception.Reason);
        Assert.Equal(HttpStatusCode.Conflict, exception.StatusCode);
    }

    [Fact]
    public void A_Body_That_Is_Not_Json_Should_Be_Used_As_The_Message()
    {
        // act
        var exception = KubernetesApiException.FromResponse(HttpStatusCode.BadGateway, "upstream connect error\n");

        // assert
        Assert.Equal("upstream connect error", exception.Message);
        Assert.Equal("BadGateway", exception.Reason);
    }

    [Fact]
    public void An_Empty_Body_Should_Be_Described_By_Its_Status_Code()
    {
        // act
        var exception = KubernetesApiException.FromResponse(HttpStatusCode.Forbidden, string.Empty);

        // assert
        Assert.Equal("Forbidden", exception.Reason);
        Assert.Equal("the server responded with 403 Forbidden", exception.Message);
    }

    [Fact]
    public async Task The_Message_Of_A_Failure_Should_Be_Printed_And_The_Command_Should_Fail()
    {
        // arrange
        var stub = new KubernetesApiStub()
            .On(HttpMethod.Post, $"{KubectlTestHelper.SubresourcesPath}/orders/suspend", HttpStatusCode.Forbidden, KubectlTestHelper.Status(403, "Forbidden", "subscriptions.subresources.cloud-streams.io \"orders\" is forbidden: User \"jane\" cannot create resource \"subscriptions/suspend\""));

        // act
        var (exitCode, output, error) = await KubectlTestHelper.RunAsync(stub, "suspend", "orders");

        // assert
        Assert.Equal(1, exitCode);
        Assert.Empty(output);
        Assert.Equal("Error from server (Forbidden): subscriptions.subresources.cloud-streams.io \"orders\" is forbidden: User \"jane\" cannot create resource \"subscriptions/suspend\"\n", error);
    }

    [Fact]
    public async Task A_Missing_Aggregated_Api_Should_Be_Reported_As_Not_Installed()
    {
        // arrange: every path answers the generic 404 of the API server, including the discovery of the group
        var stub = new KubernetesApiStub();

        // act
        var (exitCode, _, error) = await KubectlTestHelper.RunAsync(stub, "resume", "orders");

        // assert
        Assert.Equal(1, exitCode);
        Assert.Contains("aggregated API (subresources.cloud-streams.io/v1) is not installed", error);
        Assert.Contains("api.aggregation.enabled", error);
        Assert.Contains(stub.Requests, r => r.PathAndQuery == "/apis/subresources.cloud-streams.io/v1");
    }

    [Fact]
    public async Task A_Missing_Subscription_Should_Not_Be_Reported_As_A_Missing_Aggregated_Api()
    {
        // arrange
        var stub = new KubernetesApiStub()
            .On(HttpMethod.Get, "/apis/subresources.cloud-streams.io/v1", HttpStatusCode.OK, """{"kind":"APIResourceList","groupVersion":"subresources.cloud-streams.io/v1","resources":[]}""")
            .On(HttpMethod.Post, $"{KubectlTestHelper.SubresourcesPath}/orders/resume", HttpStatusCode.NotFound, KubectlTestHelper.Status(404, "NotFound", "subscriptions.cloud-streams.io \"orders\" not found"));

        // act
        var (exitCode, _, error) = await KubectlTestHelper.RunAsync(stub, "resume", "orders");

        // assert
        Assert.Equal(1, exitCode);
        Assert.Equal("Error from server (NotFound): subscriptions.cloud-streams.io \"orders\" not found\n", error);
    }

}

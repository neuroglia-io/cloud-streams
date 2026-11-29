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
/// Covers the <c>skip</c> command, which defaults to the faulted offset of the subscription
/// </summary>
public class SkipCommandTests
{

    static readonly DateTimeOffset Now = new(2026, 11, 29, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Skip_Should_Default_To_The_Faulted_Offset_Of_The_Subscription()
    {
        // arrange
        var subscription = KubectlTestHelper.Subscription("orders", "default", Now, ackedOffset: 42, faultedOffset: 42).ToJsonString();
        var stub = new KubernetesApiStub()
            .On(HttpMethod.Get, $"{KubectlTestHelper.SubscriptionsPath}/orders", HttpStatusCode.OK, subscription)
            .On(HttpMethod.Post, $"{KubectlTestHelper.SubresourcesPath}/orders/skip?offset=42", HttpStatusCode.OK, subscription);

        // act
        var (exitCode, output, error) = await KubectlTestHelper.RunAsync(stub, "skip", "orders");

        // assert
        Assert.Equal(0, exitCode);
        Assert.Empty(error);
        Assert.Equal("subscription.cloud-streams.io/orders skipped event 42\n", output);
        Assert.Equal(HttpMethod.Post, stub.Requests[^1].Method);
        Assert.Equal($"{KubectlTestHelper.SubresourcesPath}/orders/skip?offset=42", stub.Requests[^1].PathAndQuery);
        Assert.Equal("{}", stub.Requests[^1].Body);
        Assert.Equal("application/json", stub.Requests[^1].ContentType);
    }

    [Fact]
    public async Task Skip_Should_Refuse_When_The_Subscription_Is_Not_Faulted()
    {
        // arrange
        var stub = new KubernetesApiStub()
            .On(HttpMethod.Get, $"{KubectlTestHelper.SubscriptionsPath}/orders", HttpStatusCode.OK, KubectlTestHelper.Subscription("orders", "default", Now, ackedOffset: 42).ToJsonString());

        // act
        var (exitCode, output, error) = await KubectlTestHelper.RunAsync(stub, "skip", "orders");

        // assert
        Assert.Equal(1, exitCode);
        Assert.Empty(output);
        Assert.Equal("error: subscription.cloud-streams.io/orders is not faulted: there is no event to skip\n", error);
        Assert.DoesNotContain(stub.Requests, r => r.Method == HttpMethod.Post);
    }

    [Fact]
    public async Task Skip_Should_Use_The_Specified_Offset_Without_Reading_The_Subscription()
    {
        // arrange
        var stub = new KubernetesApiStub()
            .On(HttpMethod.Post, $"{KubectlTestHelper.SubresourcesPath}/orders/skip?offset=7", HttpStatusCode.OK, KubectlTestHelper.Subscription("orders", "default", Now).ToJsonString());

        // act
        var (exitCode, output, _) = await KubectlTestHelper.RunAsync(stub, "skip", "orders", "--offset", "7", "-n", "default");

        // assert
        Assert.Equal(0, exitCode);
        Assert.Equal("subscription.cloud-streams.io/orders skipped event 7\n", output);
        Assert.Single(stub.Requests);
    }

    [Fact]
    public async Task Skip_Should_Report_The_Conflict_When_The_Offset_Is_Not_The_Faulted_One()
    {
        // arrange
        var stub = new KubernetesApiStub()
            .On(HttpMethod.Post, $"{KubectlTestHelper.SubresourcesPath}/orders/skip?offset=41", HttpStatusCode.Conflict, KubectlTestHelper.Status(409, "Conflict", "the subscription 'orders' faulted on offset 42, not 41"));

        // act
        var (exitCode, _, error) = await KubectlTestHelper.RunAsync(stub, "skip", "orders", "--offset", "41");

        // assert
        Assert.Equal(1, exitCode);
        Assert.Equal("Error from server (Conflict): the subscription 'orders' faulted on offset 42, not 41\n", error);
    }

    [Fact]
    public async Task Skip_Should_Act_On_The_Specified_Namespace_And_Print_The_Subscription_When_Requested()
    {
        // arrange
        var subscription = KubectlTestHelper.Subscription("orders", "shop", Now, faultedOffset: 5).ToJsonString();
        var stub = new KubernetesApiStub()
            .On(HttpMethod.Get, "/apis/cloud-streams.io/v1/namespaces/shop/subscriptions/orders", HttpStatusCode.OK, subscription)
            .On(HttpMethod.Post, "/apis/subresources.cloud-streams.io/v1/namespaces/shop/subscriptions/orders/skip?offset=5", HttpStatusCode.OK, subscription);

        // act
        var (exitCode, output, _) = await KubectlTestHelper.RunAsync(stub, "skip", "orders", "-n", "shop", "-o", "json");

        // assert
        Assert.Equal(0, exitCode);
        Assert.Contains("\"kind\": \"Subscription\"", output);
    }

}

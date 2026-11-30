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

using CloudStreams.Kubectl.Output;
using System.Text.Json.Nodes;

/// <summary>
/// Covers the table the <c>get</c> command prints subscriptions as
/// </summary>
public class SubscriptionTableTests
{

    static readonly DateTimeOffset Now = new(2026, 11, 29, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Subscriptions_Should_Be_Rendered_With_Their_Lag_And_Faulted_Offset()
    {
        // arrange
        var orders = KubectlTestHelper.Subscription("orders", "default", Now.AddDays(-3), ackedOffset: 10);
        var payments = KubectlTestHelper.Subscription("payments", "default", Now.AddMinutes(-5).AddSeconds(-30), subscriberState: "unreachable", ackedOffset: 42, faultedOffset: 42);
        using var writer = new StringWriter();

        // act
        SubscriptionTableHelper.Write(writer, [(orders, KubectlTestHelper.Health("orders", 3)), (payments, null)], showNamespace: false, Now);

        // assert
        var expected = """
            NAME       PHASE    SUBSCRIBER    ACKED   LAG   FAULTED   AGE
            orders     active   reachable     10      3               3d
            payments   active   unreachable   42      -     42        5m30s

            """;
        Assert.Equal(expected.ReplaceLineEndings("\n"), writer.ToString().ReplaceLineEndings("\n"));
    }

    [Fact]
    public void The_Namespace_Column_Should_Come_First_When_Listing_All_Namespaces()
    {
        // arrange
        var subscription = KubectlTestHelper.Subscription("orders", "shop", Now.AddHours(-5));
        using var writer = new StringWriter();

        // act
        SubscriptionTableHelper.Write(writer, [(subscription, null)], showNamespace: true, Now);

        // assert
        var lines = writer.ToString().ReplaceLineEndings("\n").Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal("NAMESPACE   NAME     PHASE    SUBSCRIBER   ACKED   LAG   FAULTED   AGE", lines[0]);
        Assert.Equal("shop        orders   active   reachable    -       -               5h", lines[1]);
    }

    [Fact]
    public void A_Subscription_Without_Status_Should_Be_Rendered_With_Placeholders()
    {
        // arrange
        var subscription = new JsonObject
        {
            ["metadata"] = new JsonObject { ["name"] = "fresh", ["namespace"] = "default", ["creationTimestamp"] = "2026-11-29T11:59:50Z" },
            ["spec"] = new JsonObject()
        };
        using var writer = new StringWriter();

        // act
        SubscriptionTableHelper.Write(writer, [(subscription, null)], showNamespace: false, Now);

        // assert
        var lines = writer.ToString().ReplaceLineEndings("\n").Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal("fresh   -       -            -       -               10s", lines[1]);
    }

    [Fact]
    public async Task Get_Should_Show_The_Lag_From_The_Health_Subresource()
    {
        // arrange
        var list = new JsonObject { ["kind"] = "SubscriptionList", ["items"] = new JsonArray(KubectlTestHelper.Subscription("orders", "default", Now.AddDays(-1), ackedOffset: 10)) };
        var stub = new KubernetesApiStub()
            .On(HttpMethod.Get, KubectlTestHelper.SubscriptionsPath, HttpStatusCode.OK, list.ToJsonString())
            .On(HttpMethod.Get, "/apis/subresources.cloud-streams.io/v1", HttpStatusCode.OK, "{}")
            .On(HttpMethod.Get, $"{KubectlTestHelper.SubresourcesPath}/orders/health", HttpStatusCode.OK, KubectlTestHelper.Health("orders", 7).ToJsonString());

        // act
        var (exitCode, output, error) = await KubectlTestHelper.RunAsync(stub, Now, "get", "subscriptions");

        // assert
        Assert.Equal(0, exitCode);
        Assert.Empty(error);
        Assert.Equal("orders   active   reachable    10      7               24h", output.Split('\n')[1]);
    }

    [Fact]
    public async Task Get_Should_Keep_Going_And_Warn_Once_When_The_Aggregated_Api_Is_Not_Installed()
    {
        // arrange
        var list = new JsonObject
        {
            ["kind"] = "SubscriptionList",
            ["items"] = new JsonArray(KubectlTestHelper.Subscription("orders", "default", Now.AddDays(-1)), KubectlTestHelper.Subscription("payments", "default", Now.AddDays(-1)))
        };
        var stub = new KubernetesApiStub().On(HttpMethod.Get, KubectlTestHelper.SubscriptionsPath, HttpStatusCode.OK, list.ToJsonString());

        // act
        var (exitCode, output, error) = await KubectlTestHelper.RunAsync(stub, Now, "get");

        // assert
        Assert.Equal(0, exitCode);
        Assert.Single(error.Split('\n', StringSplitOptions.RemoveEmptyEntries));
        Assert.StartsWith("Warning: the lag of subscriptions is unknown: the Cloud Streams aggregated API", error);
        var lines = output.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(3, lines.Length);
        Assert.All(lines.Skip(1), l => Assert.Contains("   -   ", l));
        Assert.DoesNotContain(stub.Requests, r => r.PathAndQuery.EndsWith("/health"));
    }

    [Fact]
    public async Task Get_Should_Print_The_Subscription_As_Yaml_When_Requested()
    {
        // arrange
        var stub = new KubernetesApiStub().On(HttpMethod.Get, $"{KubectlTestHelper.SubscriptionsPath}/orders", HttpStatusCode.OK, KubectlTestHelper.Subscription("orders", "default", Now, ackedOffset: 3).ToJsonString());

        // act
        var (exitCode, output, _) = await KubectlTestHelper.RunAsync(stub, Now, "get", "subscription", "orders", "-o", "yaml");

        // assert
        Assert.Equal(0, exitCode);
        Assert.StartsWith("apiVersion: cloud-streams.io/v1\nkind: Subscription\nmetadata:\n  name: orders\n", output);
        Assert.Contains("\n  stream:\n    ackedOffset: 3\n", output);
        Assert.Contains("\n  creationTimestamp: \"2026-11-29T12:00:00Z\"\n", output);
    }

    [Theory]
    [InlineData("""{"spec":{"subscriber":{"ref":{"apiVersion":"serving.knative.dev/v1","kind":"Service","name":"billing"}}}}""", "service.serving.knative.dev/billing")]
    [InlineData("""{"spec":{"subscriber":{"ref":{"apiVersion":"v1","kind":"Service","name":"billing"}}}}""", "service/billing")]
    [InlineData("""{"spec":{"subscriber":{"sink":"billing"}}}""", "sink/billing")]
    public void A_Subscriber_Should_Be_Described_As_Kubectl_Names_Objects(string subscription, string expected)
    {
        Assert.Equal(expected, CloudStreams.Kubectl.Models.SubscriptionHelper.GetSubscriber(JsonNode.Parse(subscription)));
    }

}

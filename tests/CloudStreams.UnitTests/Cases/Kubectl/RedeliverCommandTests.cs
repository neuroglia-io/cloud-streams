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

using CloudStreams.Kubectl.Models;

/// <summary>
/// Covers the bodies of the requests sent by the <c>redeliver</c> command, and how it reports a refused redelivery
/// </summary>
public class RedeliverCommandTests
{

    const string RedeliverPath = $"{KubectlTestHelper.SubresourcesPath}/orders/redeliver";

    [Fact]
    public void The_Body_Of_A_Dead_Letter_Redelivery_Should_Reference_The_Dead_Letter()
    {
        // act
        var body = RedeliveryRequestHelper.ForDeadLetter(3);

        // assert
        Assert.Equal("""{"deadLetter":3}""", body.ToJsonString());
    }

    [Fact]
    public void The_Body_Of_An_Event_Redelivery_Should_Reference_The_Offset_And_The_Partition()
    {
        // act
        var inStream = RedeliveryRequestHelper.ForEvent(42);
        var inPartition = RedeliveryRequestHelper.ForEvent(7, PartitionReference.Parse("by-source:https://orders.example.com"));

        // assert
        Assert.Equal("""{"offset":42}""", inStream.ToJsonString());
        Assert.Equal("""{"offset":7,"partition":{"type":"by-source","id":"https://orders.example.com"}}""", inPartition.ToJsonString());
    }

    [Fact]
    public async Task Redeliver_Should_Post_The_Dead_Letter_And_Print_The_Redelivery()
    {
        // arrange
        var stub = new KubernetesApiStub().On(HttpMethod.Post, RedeliverPath, HttpStatusCode.OK, """{"subscription":"orders","offset":42,"statusCode":200}""");

        // act
        var (exitCode, output, error) = await KubectlTestHelper.RunAsync(stub, "redeliver", "orders", "--dead-letter", "3");

        // assert
        Assert.Equal(0, exitCode);
        Assert.Empty(error);
        Assert.Equal("subscription.cloud-streams.io/orders redelivered dead letter 3\nsubscription: orders\noffset: 42\nstatusCode: 200\n", output);
        Assert.Equal("""{"deadLetter":3}""", stub.Requests.Single().Body);
    }

    [Fact]
    public async Task Redeliver_Should_Post_The_Offset_And_The_Partition_Of_A_Recorded_Event()
    {
        // arrange
        var stub = new KubernetesApiStub().On(HttpMethod.Post, RedeliverPath, HttpStatusCode.OK, "{}");

        // act
        var (exitCode, output, _) = await KubectlTestHelper.RunAsync(stub, "redeliver", "orders", "--offset", "7", "--partition", "type:com.example.order.placed.v1");

        // assert
        Assert.Equal(0, exitCode);
        Assert.Equal("subscription.cloud-streams.io/orders redelivered event 7 of partition by-type:com.example.order.placed.v1\n", output);
        Assert.Equal("""{"offset":7,"partition":{"type":"by-type","id":"com.example.order.placed.v1"}}""", stub.Requests.Single().Body);
    }

    [Fact]
    public async Task Redeliver_Should_Report_That_The_Subscriber_Refused_The_Redelivery()
    {
        // arrange
        var stub = new KubernetesApiStub().On(HttpMethod.Post, RedeliverPath, HttpStatusCode.BadGateway, KubectlTestHelper.Status(502, "BadGateway", "the subscriber responded with 500 Internal Server Error"));

        // act
        var (exitCode, _, error) = await KubectlTestHelper.RunAsync(stub, "redeliver", "orders", "--offset", "42");

        // assert
        Assert.Equal(1, exitCode);
        Assert.Equal("error: the subscriber of subscription.cloud-streams.io/orders refused the redelivery of event 42: the subscriber responded with 500 Internal Server Error\n", error);
    }

    [Theory]
    [InlineData("redeliver", "orders")]
    [InlineData("redeliver", "orders", "--dead-letter", "1", "--offset", "2")]
    [InlineData("redeliver", "orders", "--dead-letter", "1", "--partition", "by-source:x")]
    public async Task Redeliver_Should_Require_Either_A_Dead_Letter_Or_An_Offset(params string[] args)
    {
        // arrange
        var stub = new KubernetesApiStub();

        // act
        var (exitCode, _, _) = await KubectlTestHelper.RunAsync(stub, args);

        // assert
        Assert.NotEqual(0, exitCode);
        Assert.Empty(stub.Requests);
    }

}

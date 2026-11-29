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
/// Covers the parsing of the <c>--partition type:id</c> arguments of the kubectl plugin
/// </summary>
public class PartitionArgumentTests
{

    [Theory]
    [InlineData("by-source:https://orders.example.com", "by-source", "https://orders.example.com")]
    [InlineData("by-type:com.example.order.placed.v1", "by-type", "com.example.order.placed.v1")]
    [InlineData("subject:orders/42", "by-subject", "orders/42")]
    [InlineData("BY-CORRELATION-ID:abc:def", "by-correlation-id", "abc:def")]
    public void A_Partition_Should_Be_Parsed_At_Its_First_Colon(string value, string expectedType, string expectedId)
    {
        // act
        var partition = PartitionReference.Parse(value);

        // assert
        Assert.Equal(expectedType, partition.Type);
        Assert.Equal(expectedId, partition.Id);
    }

    [Theory]
    [InlineData("")]
    [InlineData("by-source")]
    [InlineData(":orders")]
    [InlineData("by-source:")]
    [InlineData("by-color:red")]
    public void An_Invalid_Partition_Should_Be_Rejected(string value)
    {
        // act
        var parsed = PartitionReference.TryParse(value, out var partition, out var error);

        // assert
        Assert.False(parsed);
        Assert.Null(partition);
        Assert.False(string.IsNullOrWhiteSpace(error));
    }

    [Fact]
    public async Task An_Invalid_Partition_Should_Fail_The_Command_Before_Any_Request()
    {
        // arrange
        var stub = new KubernetesApiStub();

        // act
        var (exitCode, _, error) = await KubectlTestHelper.RunAsync(stub, "events", "--partition", "by-color:red");

        // assert
        Assert.NotEqual(0, exitCode);
        Assert.Contains("invalid partition type 'by-color'", error);
        Assert.Empty(stub.Requests);
    }

    [Fact]
    public async Task The_Partition_Should_Be_Sent_As_Query_Parameters_When_Reading_Events()
    {
        // arrange
        var path = "/apis/subresources.cloud-streams.io/v1/namespaces/default/cloudevents?direction=forwards&offset=10&length=5&partitionType=by-source&partitionId=https%3A%2F%2Forders.example.com";
        var records = """[{"offset":10,"event":{"specversion":"1.0","id":"a","type":"com.example.order.placed.v1","source":"https://orders.example.com","time":"2026-11-29T12:00:00Z"}}]""";
        var stub = new KubernetesApiStub().On(HttpMethod.Get, path, HttpStatusCode.OK, records);

        // act
        var (exitCode, output, error) = await KubectlTestHelper.RunAsync(stub, "events", "--partition", "by-source:https://orders.example.com", "--from", "10", "--limit", "5");

        // assert
        Assert.Equal(0, exitCode);
        Assert.Empty(error);
        var lines = output.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal("OFFSET   TIME                   ID   TYPE                          SOURCE                       SUBJECT", lines[0]);
        Assert.Equal("10       2026-11-29T12:00:00Z   a    com.example.order.placed.v1   https://orders.example.com", lines[1]);
    }

}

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
/// Covers the reads of the cloud event stream and of the dead letters of a subscription
/// </summary>
public class CloudEventReadTests
{

    [Fact]
    public async Task Dead_Letters_Should_Be_Listed_With_Their_Event_And_Reason()
    {
        // arrange
        var deadLetters = """
            [{"offset":1,"eventOffset":42,"event":{"specversion":"1.0","id":"e-42","source":"https://orders.example.com","type":"com.example.order.placed.v1","time":"2026-11-29T11:00:00Z","data":{}},"reason":{"type":"https://cloud-streams.io/errors/delivery-failed","title":"Delivery Failed","status":500,"detail":"The subscriber responded with 500"},"deadLetteredAt":"2026-11-29T11:00:05Z"}]
            """;
        var stub = new KubernetesApiStub().On(HttpMethod.Get, $"{KubectlTestHelper.SubresourcesPath}/orders/deadletters?direction=backwards&length=20", HttpStatusCode.OK, deadLetters);

        // act
        var (exitCode, output, error) = await KubectlTestHelper.RunAsync(stub, "dead-letters", "orders");

        // assert
        Assert.Equal(0, exitCode);
        Assert.Empty(error);
        var lines = output.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal("OFFSET   EVENT OFFSET   TIME                   ID     TYPE                          SOURCE                       REASON", lines[0]);
        Assert.Equal("1        42             2026-11-29T11:00:05Z   e-42   com.example.order.placed.v1   https://orders.example.com   Delivery Failed: The subscriber responded with 500", lines[1]);
    }

    [Fact]
    public async Task The_Most_Recent_Events_Should_Be_Read_Backwards_And_Printed_Oldest_First()
    {
        // arrange
        var records = """
            [{"offset":9,"timestamp":"2026-11-29T11:00:09Z","event":{"specversion":"1.0","id":"b","source":"s","type":"t","time":"2026-11-29T11:00:09Z"}},
             {"offset":8,"timestamp":"2026-11-29T11:00:08Z","event":{"specversion":"1.0","id":"a","source":"s","type":"t","subject":"x","time":"2026-11-29T11:00:08Z"}}]
            """;
        var stub = new KubernetesApiStub().On(HttpMethod.Get, "/apis/subresources.cloud-streams.io/v1/namespaces/tenant-a/cloudevents?direction=backwards&length=2", HttpStatusCode.OK, records);

        // act
        var (exitCode, output, _) = await KubectlTestHelper.RunAsync(stub, "events", "-n", "tenant-a", "--limit", "2");

        // assert
        Assert.Equal(0, exitCode);
        var lines = output.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.StartsWith("8 ", lines[1]);
        Assert.EndsWith("x", lines[1]);
        Assert.StartsWith("9 ", lines[2]);
    }

    [Fact]
    public void Following_Should_Continue_From_The_Offset_After_The_Last_Record()
    {
        // arrange
        var records = JsonNode.Parse("""[{"offset":3,"event":{}},{"offset":4,"event":{}}]""")!.AsArray();

        // act & assert
        Assert.Equal(5ul, EventsCommand.NextOffset(records, 3));
        Assert.Equal(3ul, EventsCommand.NextOffset([], 3));
    }

}

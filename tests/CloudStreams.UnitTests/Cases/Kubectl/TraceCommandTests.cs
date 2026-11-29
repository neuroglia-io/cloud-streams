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
using System.Text.Json.Nodes;

namespace CloudStreams.UnitTests.Cases.Kubectl;

public class TraceCommandTests
{

    static readonly DateTimeOffset Now = new(2026, 11, 29, 12, 0, 0, TimeSpan.Zero);

    static JsonNode Trace() => JsonNode.Parse("""
        {
          "offset": 0,
          "recordedAt": "2026-11-29T11:58:00Z",
          "gateway": "orders.tenant-a",
          "traceId": "4bf92f3577b34da6a3ce929d0e0e4736",
          "traceUri": "https://jaeger.example.com/trace/4bf92f3577b34da6a3ce929d0e0e4736",
          "event": { "specversion": "1.0", "id": "order-42", "source": "https://orders.example.com", "type": "com.example.order.placed.v1" },
          "partitions": [ { "type": "by-source", "id": "https://orders.example.com" } ],
          "subscriptions": [
            { "name": "billing", "outcome": "dead-lettered", "detail": "The cloud event could not be delivered, and has been dead-lettered: it can be redelivered", "offset": 41, "ackedOffset": 50, "deadLetter": { "offset": 3, "reason": { "title": "Bad Gateway", "detail": "The subscriber responded with 'BadRequest'" } } },
            { "name": "shipping", "outcome": "pending", "detail": "The subscription has yet to deliver the cloud event, behind 7 record(s): the subscription is suspended", "offset": 41, "ackedOffset": 34, "ahead": 7, "suspended": true },
            { "name": "audit", "outcome": "delivered", "detail": "The subscription is past the cloud event", "offset": 0, "ackedOffset": 12 },
            { "name": "marketing", "outcome": "filtered-out", "detail": "The cloud event doesn't match the filter of the subscription", "offset": 41 }
          ]
        }
        """)!;

    [Fact]
    public void The_Ingestion_And_The_Outcomes_Should_Be_Summarized()
    {
        // arrange
        using var writer = new StringWriter();

        // act
        TraceCommand.Write(writer, Trace(), false, Now);

        // assert
        var text = writer.ToString();
        Assert.Contains("order-42 (com.example.order.placed.v1) from https://orders.example.com", text);
        Assert.Contains("Offset:     0", text);
        Assert.Contains("(2m ago)", text);
        Assert.Contains("orders.tenant-a", text);
        Assert.Contains("https://jaeger.example.com/trace/4bf92f3577b34da6a3ce929d0e0e4736", text);
        Assert.Contains("by-source:https://orders.example.com", text);
        Assert.Contains("1 dead-lettered, 1 pending, 1 delivered, 1 filtered-out", text);
    }

    [Fact]
    public void The_Subscriptions_The_Event_Concerns_Should_Be_Listed_With_Why()
    {
        // arrange
        using var writer = new StringWriter();

        // act
        TraceCommand.Write(writer, Trace(), false, Now);

        // assert
        var lines = writer.ToString().Split('\n').Select(l => l.TrimEnd('\r')).ToList();
        var billing = Assert.Single(lines, l => l.StartsWith("billing ", StringComparison.Ordinal));
        Assert.Contains("dead-lettered", billing);
        Assert.Contains("(The subscriber responded with 'BadRequest')", billing);
        var shipping = Assert.Single(lines, l => l.StartsWith("shipping ", StringComparison.Ordinal));
        Assert.Contains(" 7 ", shipping);
        Assert.Contains("[suspended]", shipping);
        Assert.Single(lines, l => l.StartsWith("audit ", StringComparison.Ordinal));
        Assert.DoesNotContain(lines, l => l.StartsWith("marketing ", StringComparison.Ordinal));
        Assert.Contains("1 subscription(s) not concerned by the event are hidden: use --all to list them.", lines);
    }

    [Fact]
    public void Every_Subscription_Should_Be_Listed_With_All()
    {
        // arrange
        using var writer = new StringWriter();

        // act
        TraceCommand.Write(writer, Trace(), true, Now);

        // assert
        var text = writer.ToString();
        Assert.Contains("marketing ", text);
        Assert.DoesNotContain("hidden", text);
    }

}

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

using CloudStreams.Core.Api.Aggregation;
using CloudStreams.Core.Application.Configuration;
using Neuroglia.Serialization.Json;

namespace CloudStreams.UnitTests.Cases.Core;

public class CloudEventTraceTests
{

    [Theory]
    [InlineData("https://jaeger.example.com/trace/{traceId}", "4bf92f35", "https://jaeger.example.com/trace/4bf92f35")]
    [InlineData("https://grafana.example.com/explore?left={\"queries\":[{\"query\":\"{traceId}\"}]}", "4bf92f35", "https://grafana.example.com/explore?left={\"queries\":[{\"query\":\"4bf92f35\"}]}")]
    [InlineData("https://jaeger.example.com/trace/{traceId}", null, null)]
    [InlineData("https://jaeger.example.com/search", "4bf92f35", null)]
    [InlineData(null, "4bf92f35", null)]
    public void The_Trace_Should_Link_To_The_Tracing_Backend(string? template, string? traceId, string? expected)
    {
        // act
        var uri = new TracingOptions() { TraceUri = template }.GetTraceUri(traceId);

        // assert
        Assert.Equal(expected, uri?.OriginalString);
    }

    [Theory]
    [InlineData(CloudEventDeliveryOutcome.NotSelected, "not-selected")]
    [InlineData(CloudEventDeliveryOutcome.FilteredOut, "filtered-out")]
    [InlineData(CloudEventDeliveryOutcome.NotSubscribed, "not-subscribed")]
    [InlineData(CloudEventDeliveryOutcome.AwaitingAcknowledgement, "awaiting-ack")]
    [InlineData(CloudEventDeliveryOutcome.DeadLettered, "dead-lettered")]
    [InlineData(CloudEventDeliveryOutcome.Delivered, "delivered")]
    public void Outcomes_Should_Be_Serialized_As_Their_Names(CloudEventDeliveryOutcome outcome, string expected)
    {
        // act
        var json = JsonSerializer.Default.SerializeToText(new SubscriptionDeliveryTrace() { Name = "billing", Outcome = outcome, Offset = 0 });

        // assert
        Assert.Contains($"\"outcome\":\"{expected}\"", json);
        // the first offset of a stream is written, although it is the default value
        Assert.Contains("\"offset\":0", json);
    }

    [Fact]
    public void The_Trace_Of_An_Event_Should_Be_Served_By_The_Aggregated_Api_By_Its_Id()
    {
        // act
        var status = AggregatedApiRequest.TryParse("/apis/subresources.cloud-streams.io/v1/namespaces/orders/cloudevents/order%2F42/trace", "GET", out var request);

        // assert
        Assert.Equal(0, status);
        Assert.Equal("cloudevents/trace", request!.Resource.Name);
        Assert.Equal("get", request.Resource.Verb);
        Assert.Equal("order/42", request.Name);
    }

}

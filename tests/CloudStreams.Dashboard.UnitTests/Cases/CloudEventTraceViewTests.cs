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

using CloudStreams.Core;
using CloudStreams.Core.Api.Client.Services;
using CloudStreams.Core.Resources;
using CloudStreams.Dashboard.Components;
using CloudStreams.Dashboard.Pages.CloudEvents.Trace;
using CloudStreams.Dashboard.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Neuroglia;
using Neuroglia.Eventing.CloudEvents;
using Neuroglia.Serialization;
using System.Net;
using System.Text;
using Xunit;
using TraceView = CloudStreams.Dashboard.Pages.CloudEvents.Trace.View;

namespace CloudStreams.Dashboard.UnitTests.Cases;

/// <summary>
/// Covers the view that tells where a cloud event went: what happened to it for every subscription of its namespace
/// </summary>
public sealed class CloudEventTraceViewTests
    : IAsyncDisposable
{

    readonly List<HttpRequestMessage> _requests = [];
    readonly ServiceProvider _services;
    Func<HttpRequestMessage, HttpResponseMessage> _respond;

    public CloudEventTraceViewTests()
    {
        this._respond = _ => Json(HttpStatusCode.OK, Neuroglia.Serialization.Json.JsonSerializer.Default.SerializeToText(Trace()));
        var handler = new StubHandler(request => { this._requests.Add(request); return this._respond(request); });
        var http = new HttpClient(handler) { BaseAddress = new("http://localhost/") };
        this._services = new ServiceCollection()
            .AddLogging()
            .AddSingleton<IJsonSerializer>(Neuroglia.Serialization.Json.JsonSerializer.Default)
            .AddSingleton<ICloudStreamsCoreApiClient>(provider => new CloudStreamsCoreApiClient(provider, NullLoggerFactory.Instance, Neuroglia.Serialization.Json.JsonSerializer.Default, http))
            .AddSingleton<NamespaceContext>()
            .AddSingleton<IApplicationLayout, ApplicationLayout>()
            .AddSingleton<NavigationManager>(new TestNavigationManager())
            .AddSupplyValueFromQueryProvider()
            .BuildServiceProvider();
    }

    public ValueTask DisposeAsync() => this._services.DisposeAsync();

    static HttpResponseMessage Json(HttpStatusCode status, string json) => new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    static CloudEventTrace Trace() => new()
    {
        Offset = 42,
        RecordedAt = DateTimeOffset.UtcNow.AddMinutes(-5),
        Gateway = "orders.tenant-a",
        TraceId = "4bf92f3577b34da6a3ce929d0e0e4736",
        TraceUri = new("https://tracing.example.com/trace/4bf92f3577b34da6a3ce929d0e0e4736"),
        Event = new() { Id = "order-1", Source = new("https://orders.example.com"), Type = "order.placed", SpecVersion = CloudEventSpecVersion.V1.Version },
        Partitions = [new(CloudEventPartitionType.BySource, "https://orders.example.com"), new(CloudEventPartitionType.ByType, "order.placed")],
        Subscriptions =
        [
            new() { Name = "audit", Outcome = CloudEventDeliveryOutcome.NotSelected, Detail = "The event is not in the partition the subscription consumes" },
            new() { Name = "marketing", Outcome = CloudEventDeliveryOutcome.FilteredOut, Detail = "The event does not match the filter of the subscription" },
            new() { Name = "shipping", Outcome = CloudEventDeliveryOutcome.Pending, Detail = "The subscription is behind the event", Offset = 42, AckedOffset = 39, Ahead = 3, Suspended = true },
            new() { Name = "invoicing", Outcome = CloudEventDeliveryOutcome.Faulted, Detail = "The delivery of the event faulted the subscription", Offset = 42, AckedOffset = 42, Fault = new(new("https://cloud-streams.io/problems/delivery-failed"), "Delivery failed", 500, "The subscriber responded 500") },
            new() { Name = "notifications", Outcome = CloudEventDeliveryOutcome.DeadLettered, Detail = "The event could not be delivered, and has been dead-lettered", Offset = 42, AckedOffset = 50,
                DeadLetter = new() { Offset = 7, EventOffset = 42, Event = new() { Id = "order-1", Source = new("https://orders.example.com"), Type = "order.placed", SpecVersion = CloudEventSpecVersion.V1.Version }, Reason = new(new("https://cloud-streams.io/problems/delivery-failed"), "Subscriber unreachable", 503, "The subscriber did not respond in time"), DeadLetteredAt = DateTimeOffset.UtcNow.AddMinutes(-1) } },
            new() { Name = "billing", Outcome = CloudEventDeliveryOutcome.Delivered, Detail = "The subscription is past the event", Offset = 42, AckedOffset = 50 }
        ]
    };

    async Task<string> RenderAsync(string uri)
    {
        ((TestNavigationManager)this._services.GetRequiredService<NavigationManager>()).Set(uri);
        await using var renderer = new HtmlRenderer(this._services, this._services.GetRequiredService<ILoggerFactory>());
        return await renderer.Dispatcher.InvokeAsync(async () =>
        {
            var root = await renderer.RenderComponentAsync<TraceView>();
            await root.QuiescenceTask;
            return root.ToHtmlString();
        });
    }

    static async Task<string> RenderBadgeAsync(CloudEventDeliveryOutcome outcome)
    {
        await using var services = new ServiceCollection().AddLogging().BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());
        return await renderer.Dispatcher.InvokeAsync(async () => (await renderer.RenderComponentAsync<DeliveryOutcomeBadge>(ParameterView.FromDictionary(new Dictionary<string, object?>() { [nameof(DeliveryOutcomeBadge.Outcome)] = outcome }))).ToHtmlString());
    }

    [Theory]
    [InlineData(CloudEventDeliveryOutcome.Delivered, "text-bg-success", "delivered")]
    [InlineData(CloudEventDeliveryOutcome.Pending, "text-bg-info", "pending")]
    [InlineData(CloudEventDeliveryOutcome.AwaitingAcknowledgement, "text-bg-warning", "awaiting ack")]
    [InlineData(CloudEventDeliveryOutcome.Faulted, "text-bg-danger", "faulted")]
    [InlineData(CloudEventDeliveryOutcome.DeadLettered, "text-bg-danger", "dead-lettered")]
    [InlineData(CloudEventDeliveryOutcome.FilteredOut, "bg-secondary-subtle", "filtered out")]
    [InlineData(CloudEventDeliveryOutcome.NotSelected, "bg-secondary-subtle", "not selected")]
    [InlineData(CloudEventDeliveryOutcome.NotSubscribed, "bg-secondary-subtle", "not subscribed")]
    [InlineData(CloudEventDeliveryOutcome.Unknown, "text-bg-secondary", "unknown")]
    public async Task Outcomes_Should_Have_A_Badge_With_Their_Semantic_Color_And_Word(CloudEventDeliveryOutcome outcome, string color, string label)
    {
        var html = await RenderBadgeAsync(outcome);
        Assert.Contains($"class=\"badge {color}", html);
        Assert.Contains(label, html);
        Assert.Contains(DeliveryOutcomeBadge.IconClass(outcome), html);
    }

    [Fact]
    public void Only_Subscriptions_That_Deliver_The_Event_Should_Be_Concerned()
    {
        var notConcerned = Enum.GetValues<CloudEventDeliveryOutcome>().Where(o => !DeliveryOutcomeBadge.IsConcerned(o));
        Assert.Equal([CloudEventDeliveryOutcome.NotSelected, CloudEventDeliveryOutcome.FilteredOut, CloudEventDeliveryOutcome.NotSubscribed], notConcerned);
        Assert.Equal(Enum.GetValues<CloudEventDeliveryOutcome>().Length, DeliveryOutcomeBadge.Order.Distinct().Count());
    }

    [Fact]
    public void Summary_Should_Count_Subscriptions_Per_Outcome_Those_Concerned_First()
    {
        var trace = Trace();
        trace.Subscriptions.Add(new() { Name = "warehouse", Outcome = CloudEventDeliveryOutcome.Delivered });
        Assert.Equal("1 pending · 1 faulted · 1 dead-lettered · 2 delivered · 1 filtered out · 1 not selected", CloudEventTraceStore.Describe(trace));
        Assert.Equal((CloudEventDeliveryOutcome.Delivered, 2), CloudEventTraceStore.Summarize(trace)[3]);
    }

    [Fact]
    public void Href_Should_Carry_The_Id_Source_And_Namespace_Of_The_Event()
    {
        Assert.Equal("events/trace?id=order%201&source=https%3A%2F%2Forders.example.com&namespace=tenant-a", TraceView.Href("order 1", "https://orders.example.com", "tenant-a"));
        Assert.Equal("events/trace?id=order-1", TraceView.Href("order-1"));
    }

    [Fact]
    public async Task Query_String_Should_Fill_The_Form_And_Trace_The_Event()
    {
        var html = await RenderAsync("http://localhost/events/trace?id=order-1&source=https%3A%2F%2Forders.example.com");
        var request = Assert.Single(this._requests);
        Assert.Equal("/api/resources/v1/namespaces/default/cloudevents/trace", request.RequestUri!.AbsolutePath);
        Assert.Contains("id=order-1", request.RequestUri.Query);
        Assert.Contains("source=https%3A%2F%2Forders.example.com", request.RequestUri.Query);
        Assert.Contains("id=\"trace-id\"", html);
        Assert.Contains("value=\"order-1\"", html);
        Assert.Contains("value=\"https://orders.example.com\"", html);
    }

    [Fact]
    public async Task Without_An_Id_Nothing_Should_Be_Traced()
    {
        var html = await RenderAsync("http://localhost/events/trace");
        Assert.Empty(this._requests);
        Assert.DoesNotContain("ingestion-title", html);
    }

    [Fact]
    public async Task Trace_Should_Show_The_Ingestion_Of_The_Event()
    {
        var html = await RenderAsync("http://localhost/events/trace?id=order-1");
        Assert.Contains("orders.tenant-a", html);
        Assert.Contains("4bf92f3577b34da6a3ce929d0e0e4736", html);
        Assert.Contains("href=\"https://tracing.example.com/trace/4bf92f3577b34da6a3ce929d0e0e4736\"", html);
        Assert.Contains("Open trace", html);
        Assert.Contains("href=\"events?partitionType=BySource&amp;partitionId=https%3A%2F%2Forders.example.com&amp;namespace=default\"", html);
    }

    [Fact]
    public async Task Trace_Should_Show_Concerned_Subscriptions_With_Their_Outcome_And_Collapse_The_Others()
    {
        var html = await RenderAsync("http://localhost/events/trace?id=order-1");
        foreach (var name in new[] { "shipping", "invoicing", "notifications", "billing" }) Assert.Contains($"href=\"subscriptions/default/{name}\"", html);
        Assert.DoesNotContain("href=\"subscriptions/default/audit\"", html);
        Assert.DoesNotContain("href=\"subscriptions/default/marketing\"", html);
        Assert.Contains("Not concerned (2)", html);
        Assert.Contains("aria-expanded=\"false\" aria-controls=\"trace-not-concerned\"", html);
        Assert.Contains("outcome-dead-lettered", html);
        Assert.Contains("3 ahead", html);
        Assert.Contains("suspended", html);
        Assert.Contains("Subscriber unreachable", html);
        Assert.Contains("The subscriber did not respond in time", html);
        Assert.Contains("href=\"subscriptions/default/notifications#failures-title\"", html);
        Assert.Contains("Delivery failed", html);
        Assert.Contains("The subscriber responded 500", html);
        Assert.Contains("Outcomes are inferred from the state of the subscriptions", html);
    }

    [Fact]
    public void Toggling_Should_Show_And_Hide_The_Subscriptions_The_Event_Does_Not_Concern()
    {
        using var store = new CloudEventTraceStore(this._services.GetRequiredService<ICloudStreamsCoreApiClient>(), this._services.GetRequiredService<NamespaceContext>());
        var shown = new List<bool>();
        using var subscription = store.ShowNotConcerned.Subscribe(shown.Add);
        store.ToggleNotConcerned();
        store.ToggleNotConcerned();
        Assert.Equal([false, true, false], shown);
    }

    [Fact]
    public async Task Event_Not_Found_Should_Show_Why()
    {
        const string detail = "No cloud event with the id order-9 is among the 10000 most recent of the namespace default. It may be older, have expired, or never have been recorded";
        this._respond = _ => Json(HttpStatusCode.NotFound, $"{{\"type\":\"https://cloud-streams.io/problems/cloud-event-not-found\",\"title\":\"Not Found\",\"status\":404,\"detail\":\"{detail}\"}}");
        var html = await RenderAsync("http://localhost/events/trace?id=order-9");
        Assert.Contains("Cloud event not found.", html);
        Assert.Contains(detail, html);
        Assert.Contains("alert-warning", html);
        Assert.DoesNotContain("ingestion-title", html);
    }

    [Fact]
    public async Task Other_Failures_Should_Be_Shown_As_Errors()
    {
        this._respond = _ => Json(HttpStatusCode.Forbidden, "{\"title\":\"Forbidden\",\"status\":403,\"detail\":\"You may not read the cloud events of the namespace default\"}");
        var html = await RenderAsync("http://localhost/events/trace?id=order-1");
        Assert.Contains("alert-danger", html);
        Assert.Contains("You may not read the cloud events of the namespace default", html);
        Assert.DoesNotContain("Cloud event not found.", html);
    }

    sealed class TestNavigationManager
        : NavigationManager
    {

        public TestNavigationManager() => this.Initialize("http://localhost/", "http://localhost/events/trace");

        public void Set(string uri) => this.Uri = uri;

        protected override void NavigateToCore(string uri, NavigationOptions options) => this.Uri = this.ToAbsoluteUri(uri).ToString();

    }

    sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> respond)
        : HttpMessageHandler
    {

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => Task.FromResult(respond(request));

    }

}

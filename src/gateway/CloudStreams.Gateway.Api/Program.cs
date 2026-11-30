// Copyright � 2024-Present The Cloud Streams Authors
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
using CloudStreams.Core.Api;
using CloudStreams.Core.Api.HealthChecks;
using CloudStreams.Core.Api.Hubs;
using CloudStreams.Core.Application.Configuration;
using CloudStreams.Core.Application.Services;
using CloudStreams.Core.Application.Validation;
using CloudStreams.Gateway.Api.Hubs;
using CloudStreams.Gateway.Api.Services;
using CloudStreams.Gateway.Application.Commands.CloudEvents;
using CloudStreams.Gateway.Application.Configuration;
using CloudStreams.Gateway.Application.Services;
using CloudStreams.Gateway.Controllers;
using HealthChecks.UI.Client;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Swashbuckle.AspNetCore.SwaggerUI;

CloudStreamsDefaults.Telemetry.ActivitySource = new("Cloud Streams Gateway");

var builder = WebApplication.CreateBuilder(args);
builder.Configuration.AddEnvironmentVariables(GatewayOptions.EnvironmentVariablePrefix);

// Read gateway name from environment (CLOUDSTREAMS_GATEWAY_NAME)
var gatewayOptions = new GatewayOptions();
builder.Configuration.Bind(gatewayOptions);

builder.UseCloudStreams(builder =>
{
    builder.UseCoreApi();
    builder.RegisterApplicationPart<EventsController>();
    builder.RegisterMediationAssembly<ConsumeEventCommand>();
    builder.RegisterValidationAssembly<CloudEventValidator>();
    builder.RegisterHealthCheck(healthChecks => healthChecks.AddCheck<AdmissionControlHealthCheck>("admission"));
    
    // Use pod-specific name for OpenTelemetry (e.g., gateway-mozart, gateway-content)
    if (!string.IsNullOrWhiteSpace(gatewayOptions.Name))
    {
        builder.WithServiceName(gatewayOptions.Name);
    }
    else
    {
        builder.WithServiceName("cloud-streams-gateway");
    }
});

builder.Services.Configure<GatewayOptions>(builder.Configuration);
builder.Services.AddHostedService<DatabaseProvisioner>();
builder.Services.AddSingleton<GatewayConfiguration>();
builder.Services.AddSingleton<IGatewayConfiguration>(provider => provider.GetRequiredService<GatewayConfiguration>());
builder.Services.AddSingleton<IHostedService>(provider => provider.GetRequiredService<GatewayConfiguration>());
builder.Services.AddSingleton<CloudEventAdmissionControl>();
builder.Services.AddSingleton<ICloudEventAdmissionControl>(provider => provider.GetRequiredService<CloudEventAdmissionControl>());
builder.Services.AddSingleton<IGatewayAdmissionTester>(provider => provider.GetRequiredService<CloudEventAdmissionControl>());
builder.Services.AddSingleton<IPublisherAuthorizer, PublisherAuthorizer>();
builder.Services.AddSingleton<ICloudEventAuthorizationManager, CloudEventAuthorizationManager>();
builder.Services.AddHostedService<CloudEventHubDispatcher>();
builder.Services.AddCloudStreamsTransports(builder.Configuration);
builder.Services.AddHostedService<IngestionFeedService>();
builder.Services.AddSingleton<IJsonSchemaGenerator, JsonSchemaGenerator>();
builder.Services.Configure<JsonSchemaRegistryOptions>(builder.Configuration.GetSection(JsonSchemaRegistryOptions.ConfigurationSectionName));
builder.Services.AddSingleton<IJsonSchemaRegistry, MemoryJsonSchemaRegistry>();
builder.Services.AddSingleton<IGatewayMetrics, GatewayMetrics>();
builder.Services.AddSingleton<ICloudEventRateLimiter, RedisCloudEventRateLimiter>();
builder.Services.AddSingleton<ICloudEventDeduplicator, RedisCloudEventDeduplicator>();
builder.Services.AddScoped<ICloudEventPublisher, MediatorCloudEventPublisher>();
builder.Services.AddSingleton<RegisteredSchemaResolver>();

// in Kubernetes mode, the Kubernetes API server may serve the operations of subscriptions that aren't plain verbs, authorized by Kubernetes RBAC
builder.AddCloudStreamsAggregatedApi();

using var app = builder.Build();

app.UseForwardedHeaders();
// the aggregated API is served on its own port, to the Kubernetes API server only
app.UseCloudStreamsAggregatedApi();
app.UseManagementApiIsolation();

if (app.Environment.IsDevelopment()) app.UseWebAssemblyDebugging();
app.UseExceptionHandler();
app.UseResponseCompression();
app.UseBlazorFrameworkFiles();
app.UseStaticFiles();
app.UseRouting();
app.UseAuthentication();
// health checks run before authorization, which would otherwise apply the policy of the dashboard's fallback page to them, and redirect probes to sign in
app.UseCloudStreamsHealthChecks();
app.UseAuthorization();
app.UseSwagger(builder =>
{
    builder.RouteTemplate = "api/{documentName}/doc/oas.{json|yaml}";
});
app.UseSwaggerUI(builder =>
{
    builder.DocExpansion(DocExpansion.None);
    builder.SwaggerEndpoint("/api/v1/doc/oas.json", "Cloud Streams Gateway API v1");
    builder.RoutePrefix = "api/doc";
    builder.DisplayOperationId();
});
app.MapControllers();
app.MapHub<ResourceEventWatchHub>("api/ws/resources/watch").RequireAuthorization(CloudStreamsAuthenticationDefaults.ReadPolicy).WithMetadata(new NamespaceFilteredAttribute());
app.MapHub<CloudEventHub>("api/ws/events").RequireAuthorization(CloudStreamsAuthenticationDefaults.ReadPolicy).WithMetadata(new NamespaceFilteredAttribute());
app.MapMcp("mcp").RequireAuthorization(CloudStreamsAuthenticationDefaults.ReadPolicy).WithMetadata(new NamespaceFilteredAttribute());
app.MapCloudStreamsAuthenticationEndpoints();
// paths of the API that serve nothing are not the dashboard's pages
app.MapApiNotFound();
app.MapFallbackToFile("index.html").RequireAuthorization(CloudStreamsAuthenticationDefaults.DashboardPagePolicy);

await app.RunAsync();
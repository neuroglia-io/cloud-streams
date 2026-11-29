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

using CloudStreams.Broker.Application.Configuration;
using CloudStreams.Broker.Application.Services;
using CloudStreams.Core;
using CloudStreams.Core.Api;
using CloudStreams.Core.Api.Configuration;
using CloudStreams.Core.Api.Services;
using CloudStreams.Core.Application.Services;
using CloudStreams.Core.Api.HealthChecks;
using CloudStreams.Core.Application.Validation;
using CloudStreams.Core.Resources;
using CloudStreams.Core.Transports;
using Neuroglia.Data.Infrastructure.ResourceOriented.Services;

CloudStreamsDefaults.Telemetry.ActivitySource = new("Cloud Streams Broker");

var builder = WebApplication.CreateBuilder(args);
builder.Configuration.AddEnvironmentVariables(BrokerOptions.EnvironmentVariablePrefix);

// Read broker name from environment (CLOUDSTREAMS_BROKER_NAME)
var brokerOptions = new BrokerOptions();
builder.Configuration.Bind(brokerOptions);

builder.UseCloudStreams(builder =>
{
    // validates the cloud events produced by subscription mutations
    builder.RegisterValidationAssembly<CloudEventValidator>();
    // Use pod-specific name for OpenTelemetry (e.g., broker-mozart, broker-content)
    if (!string.IsNullOrWhiteSpace(brokerOptions.Name))
    {
        builder.WithServiceName(brokerOptions.Name);
    }
    else
    {
        builder.WithServiceName("cloud-streams-broker");
    }
});

builder.Services.Configure<BrokerOptions>(builder.Configuration);
builder.Services.AddSingleton<IBrokerMetrics, BrokerMetrics>();
// replicas hold a lease on the subscriptions they handle, unless leases are disabled (see #154)
if (brokerOptions.Leases.Enabled) builder.Services.AddSingleton<ISubscriptionLeaseManager, RedisSubscriptionLeaseManager>();
else builder.Services.AddSingleton<ISubscriptionLeaseManager, UnrestrictedSubscriptionLeaseManager>();
builder.Services.AddCloudStreamsTransports(builder.Configuration);
// in Kubernetes mode, what happens to the delivery of subscriptions is recorded as Kubernetes events, which 'kubectl describe subscription' lists
builder.Services.AddSingleton<IResourceEventRecorder>(provider => provider.GetRequiredService<ResourceStoreOptions>().UsesKubernetes
    ? ActivatorUtilities.CreateInstance<KubernetesEventRecorder>(provider, KubernetesEventRecorder.BrokerController)
    : NullResourceEventRecorder.Instance);
builder.Services.AddSingleton<SubscriptionManager>();
builder.Services.AddSingleton<IResourceController<Subscription>>(provider => provider.GetRequiredService<SubscriptionManager>());
builder.Services.AddHostedService(provider => provider.GetRequiredService<SubscriptionManager>());

using var app = builder.Build();

app.UseForwardedHeaders();

app.UseResponseCompression();
app.UseCloudStreamsHealthChecks();

await app.RunAsync();
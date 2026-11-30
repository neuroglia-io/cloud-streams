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

using CloudStreams.Core.Application.Validation;
using Microsoft.Extensions.DependencyInjection.Extensions;
using CloudStreams.Core.Application.Configuration;
using CloudStreams.Core.Api.Configuration;
using CloudStreams.Core.Api.HealthChecks;
using CloudStreams.Core.Application;
using CloudStreams.Core.Application.Commands.Resources;
using CloudStreams.Core.Application.Services;
using KurrentDB.Client.Extensions.OpenTelemetry;
using FluentValidation;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.ResponseCompression;
using Microsoft.OpenApi.Models;
using Neuroglia.Data.Expressions.JQ;
using Neuroglia.Data.Infrastructure.EventSourcing;
using Neuroglia.Data.Infrastructure.ResourceOriented.Redis;
using Neuroglia.Data.PatchModel.Services;
using Neuroglia.Mediation.Services;
using Neuroglia.Security.Services;
using Neuroglia.Serialization.Json;
using Neuroglia.Serialization.Yaml;
using OpenTelemetry.Logs;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using System.Reflection;

namespace CloudStreams.Core.Api.Services;

/// <summary>
/// Represents the default implementation of the <see cref="ICloudStreamsApplicationBuilder"/>
/// </summary>
public class CloudStreamsApplicationBuilder
    : ICloudStreamsApplicationBuilder
{

    /// <summary>
    /// Gets the log categories of the HTTP clients used by the OpenTelemetry OTLP exporters
    /// </summary>
    public static readonly IReadOnlyList<string> OtlpExporterLogCategories =
    [
        "System.Net.Http.HttpClient.OtlpTraceExporter",
        "System.Net.Http.HttpClient.OtlpMetricExporter",
        "System.Net.Http.HttpClient.OtlpLogExporter"
    ];

    /// <summary>
    /// Initializes a new <see cref="CloudStreamsApplicationBuilder"/>
    /// </summary>
    /// <param name="configuration">The current <see cref="ConfigurationManager"/></param>
    /// <param name="environment">The current <see cref="IHostEnvironment"/></param>
    /// <param name="services">The current <see cref="IServiceCollection"/></param>
    /// <param name="logging">The service used to configure and build logging</param>
    public CloudStreamsApplicationBuilder(ConfigurationManager configuration, IHostEnvironment environment, IServiceCollection services, ILoggingBuilder logging)
    {
        var kurrentDBConnectionString = configuration.GetConnectionString("kurrentdb")!;
        var redisConnectionString = configuration.GetConnectionString("redis")!;
        this.Configuration = configuration;
        this.Environment = environment;
        this.Services = services;
        this.Logging = logging;
        this.Services.Configure<OutboundRequestOptions>(configuration.GetSection(OutboundRequestOptions.ConfigurationSection));
        // links the traces of cloud events to the tracing backend their spans are exported to, e.g. in the trace of a cloud event
        this.Services.Configure<TracingOptions>(configuration.GetSection(TracingOptions.ConfigurationSection));
        this.Services.AddSingleton<OutboundRequestPolicy>();
        // the default client sends the requests resources configure (deliveries, mutation webhooks, health checks): their destinations are subject to the outbound policy (see #148)
        this.Services.AddHttpClient(Microsoft.Extensions.Options.Options.DefaultName).ConfigurePrimaryHttpMessageHandler(provider => new SocketsHttpHandler() { ConnectCallback = provider.GetRequiredService<OutboundRequestPolicy>().ConnectAsync, PooledConnectionLifetime = TimeSpan.FromMinutes(5) });
        this.Services.AddResponseCompression(options =>
        {
            options.EnableForHttps = true;
            options.Providers.Add<BrotliCompressionProvider>();
            options.Providers.Add<GzipCompressionProvider>();
        });
        this.Services.AddProblemDetails();
        this.Services.AddExceptionHandler<ProblemDetailsExceptionHandler>();
        this.Services.AddCloudStreamsAuthentication(configuration);
        this.Services.Configure<ManagementApiOptions>(configuration.GetSection(ManagementApiOptions.ConfigurationSection));
        this.Services.AddEndpointsApiExplorer();
        this.Services.AddCoreApiCommands();
        this.Services.AddSingleton<IResourceValidator, CloudStreamsResourceValidator>();
        this.Services.AddCoreApiQueries();
        this.Services.AddSerialization();
        this.Services.AddJsonSerializer();
        this.Services.AddYamlDotNetSerializer();
        this.Services.AddSingleton<IHttpContextAccessor, HttpContextAccessor>();
        this.Services.AddSingleton<IUserAccessor, HttpContextUserAccessor>();
        this.Services.AddSingleton<IUserInfoProvider, UserInfoProvider>();
        //this.Services.AddPluginProvider(this.Configuration);
        //this.Services.AddPlugin<IEventStore>();
        //this.Services.AddPlugin<IProjectionManager>();
        //this.Services.AddPlugin<IDatabase>();
        this.Services.AddKurrentDBClient(kurrentDBConnectionString);
        this.Services.AddKurrentDBPersistentSubscriptionsClient(kurrentDBConnectionString);
        this.Services.AddKurrentDBProjectionManagementClient(kurrentDBConnectionString);
        this.Services.AddKurrentDBEventStore();
        this.Services.AddKurrentDBProjectionManager();
        this.Services.TryAddSingleton<StackExchange.Redis.IConnectionMultiplexer>(_ =>
        {
            var options = StackExchange.Redis.ConfigurationOptions.Parse(redisConnectionString);
            options.AbortOnConnectFail = false;
            return StackExchange.Redis.ConnectionMultiplexer.Connect(options);
        });
        // resources are stored in Redis, or as Kubernetes custom resources, which the configuration chooses (see #275)
        var resourceStore = new ResourceStoreOptions();
        configuration.GetSection(ResourceStoreOptions.ConfigurationSection).Bind(resourceStore);
        resourceStore.Validate();
        this.Services.AddSingleton(resourceStore);
        if (resourceStore.UsesKubernetes)
        {
            this.Services.AddSingleton(resourceStore.Kubernetes);
            this.Services.TryAddSingleton<k8s.IKubernetes>(_ => new k8s.Kubernetes(KubernetesClientConfigurationFactory.Create(resourceStore.Kubernetes)));
            this.Services.AddSingleton<KubernetesResourceDatabase>();
            this.Services.AddSingleton<Neuroglia.Data.Infrastructure.ResourceOriented.Services.IDatabase>(provider => provider.GetRequiredService<KubernetesResourceDatabase>());
            // coordination uses Kubernetes too: the health monitors' leases, and the data-protection keys of the dashboard's cookies (see #280)
            this.Services.TryAddSingleton(TimeProvider.System);
            this.Services.TryAddSingleton<IHealthMonitorLeaseManager, KubernetesHealthMonitorLeaseManager>();
            this.Services.TryAddSingleton<Microsoft.AspNetCore.DataProtection.Repositories.IXmlRepository, KubernetesXmlRepository>();
            // subscribers, replies and dead letters may refer to addressable Kubernetes objects, e.g. Knative Services, whose address is read from their status
            this.Services.TryAddSingleton<CloudStreams.Core.Transports.Services.IAddressableResolver, KubernetesAddressableResolver>();
        }
        else
        {
            // registered in place of the base Redis database, whose updates are not atomic (see #161)
            this.Services.AddSingleton<AtomicRedisDatabase>();
            this.Services.AddSingleton<RedisDatabase>(provider => provider.GetRequiredService<AtomicRedisDatabase>());
            this.Services.AddSingleton<Neuroglia.Data.Infrastructure.ResourceOriented.Services.IDatabase>(provider => provider.GetRequiredService<AtomicRedisDatabase>());
        }
        // a single process at a time monitors the health of each gateway and broker (see #180)
        this.Services.TryAddSingleton<IHealthMonitorLeaseManager, RedisHealthMonitorLeaseManager>();
        this.Services.AddSingleton<IPartitionIndex, RedisPartitionIndex>();
        // resources have no events, unless the process records them, e.g. as Kubernetes events in Kubernetes mode
        this.Services.TryAddSingleton<IResourceEventRecorder>(NullResourceEventRecorder.Instance);
        // the retention policy of the stream is applied at startup, and KurrentDB enforces it (see #206)
        var retention = new RetentionOptions();
        configuration.GetSection(RetentionOptions.ConfigurationSection).Bind(retention);
        retention.GetPolicy();
        this.Services.Configure<RetentionOptions>(configuration.GetSection(RetentionOptions.ConfigurationSection));
        this.Services.AddSingleton<IStreamRetentionStore, KurrentDBStreamRetentionStore>();
        this.Services.AddHostedService<StreamRetentionInitializer>();
        this.Services.AddSingleton<CloudEventStore>();
        this.Services.AddSingleton<ICloudEventStore>(provider => provider.GetRequiredService<CloudEventStore>());
        this.Services.AddSingleton<IHostedService>(provider => provider.GetRequiredService<CloudEventStore>());
        this.Services.TryAddSingleton<IDeadLetterStore, EventStoreDeadLetterStore>();
        this.Services.TryAddScoped<CloudEventSubscriptionManager>();
        if (resourceStore.UsesKubernetes) this.Services.AddHostedService<KubernetesDatabaseInitializer>();
        else this.Services.AddHostedService<Application.Services.DatabaseInitializer>();
        this.Services.AddSingleton<IAdmissionControl, AdmissionControl>();
        this.Services.AddSingleton<ResourceDryRun>();
        this.Services.AddSingleton<IVersionControl, VersionControl>();
        this.Services.AddSingleton<IResourceRepository, ResourceRepository>();
        this.Services.AddSingleton<IPatchHandler, JsonMergePatchHandler>();
        this.Services.AddSingleton<IPatchHandler, JsonPatchHandler>();
        this.Services.AddSingleton<IPatchHandler, JsonStrategicMergePatchHandler>();
        this.Services.AddJQExpressionEvaluator();
        this.Services.AddSwaggerGen(builder =>
        {
            builder.CustomOperationIds(o =>
            {
                var action = (ControllerActionDescriptor)o.ActionDescriptor;
                return $"{action.ActionName}".ToCamelCase();
            });
            builder.ResolveConflictingActions(apiDescriptions => apiDescriptions.First());
            builder.SwaggerDoc("v1", new OpenApiInfo
            {
                Title = "Cloud Streams REST API",
                Version = "v1",
                Description = "The Open API documentation for the Cloud Streams REST API",
                License = new OpenApiLicense()
                {
                    Name = "Apache-2.0",
                    Url = new("https://raw.githubusercontent.com/neuroglia-io/cloud-streams/main/LICENSE")
                },
                Contact = new()
                {
                    Name = "The Cloud Streams Authors",
                    Url = new Uri("https://github.com/neuroglia-io/cloud-streams")
                }
            });
            builder.IncludeXmlComments(typeof(Broker).Assembly.Location.Replace(".dll", ".xml"));
        });
    }

    /// <inheritdoc/>
    public ConfigurationManager Configuration { get; }

    /// <inheritdoc/>
    public IHostEnvironment Environment { get; }

    /// <inheritdoc/>
    public ILoggingBuilder Logging { get; }

    /// <inheritdoc/>
    public IServiceCollection Services { get; }

    /// <summary>
    /// Gets the Cloud Streams application service name
    /// </summary>
    protected string ServiceName { get; set; } = "cloud-streams";

    /// <summary>
    /// Gets the Cloud Streams application service version
    /// </summary>
    protected string? ServiceVersion { get; set; }

    /// <summary>
    /// Gets an <see cref="HashSet{T}"/> containing the assemblies to scan for mediation components
    /// </summary>
    protected HashSet<Assembly> ApplicationParts { get; } = [];

    /// <summary>
    /// Gets an <see cref="HashSet{T}"/> containing the assemblies to scan for mediation components
    /// </summary>
    protected HashSet<Assembly> MediationAssemblies { get; } = [typeof(CloudStreamsApplicationBuilder).Assembly];

    /// <summary>
    /// Gets an <see cref="HashSet{T}"/> containing the assemblies to scan for fluent validators
    /// </summary>
    protected HashSet<Assembly> ValidationAssemblies { get; } = [];

    /// <summary>
    /// Gets a <see cref="List{T}"/> containing the <see cref="Action{T}"/>s used to setup the application health checks
    /// </summary>
    protected List<Action<IHealthChecksBuilder>> HealthCheckConfigurations { get; } = [];

    /// <inheritdoc/>
    public virtual ICloudStreamsApplicationBuilder WithServiceName(string name, string? version = null)
    {
        if (string.IsNullOrWhiteSpace(name)) throw new ArgumentNullException(nameof(name));
        this.ServiceName = name;
        this.ServiceVersion = version;
        return this;
    }

    /// <inheritdoc/>
    public virtual ICloudStreamsApplicationBuilder RegisterApplicationPart<TMarkup>()
    {
        var assembly = typeof(TMarkup).Assembly;
        this.ApplicationParts.Add(assembly);
        return this;
    }

    /// <inheritdoc/>
    public virtual ICloudStreamsApplicationBuilder RegisterMediationAssembly<TMarkup>()
    {
        var assembly = typeof(TMarkup).Assembly;
        this.MediationAssemblies.Add(assembly);
        return this;
    }

    /// <inheritdoc/>
    public virtual ICloudStreamsApplicationBuilder RegisterValidationAssembly<TMarkup>()
    {
        var assembly = typeof(TMarkup).Assembly;
        this.ValidationAssemblies.Add(assembly);
        return this;
    }

    /// <inheritdoc/>
    public virtual ICloudStreamsApplicationBuilder RegisterHealthCheck(Action<IHealthChecksBuilder> setup)
    {
        ArgumentNullException.ThrowIfNull(setup);
        this.HealthCheckConfigurations.Add(setup);
        return this;
    }

    /// <inheritdoc/>
    public virtual void Build()
    {
        var mvc = this.Services.AddControllers(options =>
        {
            options.InputFormatters.Add(new YamlInputFormatter(YamlSerializer.Default));
            options.OutputFormatters.Add(new YamlOutputFormatter(YamlSerializer.Default));
        });
        mvc.AddJsonOptions(options => JsonSerializer.DefaultOptionsConfiguration(options.JsonSerializerOptions));
        foreach(var applicationPart in this.ApplicationParts) mvc.AddApplicationPart(applicationPart);

        var healthChecks = this.Services.AddHealthChecks().AddCloudStreamsHealthChecks();
        foreach(var configureHealthChecks in this.HealthCheckConfigurations) configureHealthChecks(healthChecks);

        var resourceBuilder = ResourceBuilder.CreateDefault().AddService(serviceName: this.ServiceName, serviceVersion: this.ServiceVersion);
        CloudStreamsDefaults.Telemetry.ActivitySource = new(this.ServiceName, this.ServiceVersion);

        this.Logging.AddOpenTelemetry(builder =>
        {
            builder.SetResourceBuilder(resourceBuilder);
            builder.IncludeFormattedMessage = true;
            builder.IncludeScopes = true;
            builder.ParseStateValues = true;
            builder.AddOtlpExporter();
        });
        this.Logging.Configure(options =>
        {
            options.ActivityTrackingOptions = ActivityTrackingOptions.TraceId | ActivityTrackingOptions.SpanId;
        });
        // the OTLP exporters send through IHttpClientFactory, which logs 4 informational lines per export and per signal, drowning the application's own logs (see #125).
        // they are lowered to warnings unless explicitly configured, e.g. with 'Logging__LogLevel__System.Net.Http.HttpClient.OtlpTraceExporter=Information'
        foreach (var category in OtlpExporterLogCategories)
        {
            if (string.IsNullOrWhiteSpace(this.Configuration[$"Logging:LogLevel:{category}"])) this.Logging.AddFilter(category, LogLevel.Warning);
        }

        var telemetry = this.Services.AddOpenTelemetry();
        telemetry = telemetry.WithTracing(builder =>
        {
            builder
                .AddSource("*")
                .AddSource(this.ServiceName)
                .AddSource("Neuroglia.Data.Infrastructure.ResourceOriented")
                .AddSource("Neuroglia.Mediation")
                .SetResourceBuilder(resourceBuilder)
                .AddAspNetCoreInstrumentation()
                .AddHttpClientInstrumentation()
                .AddRedisInstrumentation()
                .AddKurrentDBClientInstrumentation()
                .AddOtlpExporter();
        });
        telemetry = telemetry.WithMetrics(builder =>
        {
            builder
                .AddMeter("*")
                .AddMeter(this.ServiceName)
                .SetResourceBuilder(resourceBuilder)
                .AddAspNetCoreInstrumentation()
                .AddHttpClientInstrumentation()
                .AddOtlpExporter();
        });

        this.Services.AddMediator(options =>
        {
            options.ScanAssembly(typeof(CreateResourceCommand).Assembly);
            options.UseDefaultPipelineBehavior(typeof(GuardExceptionHandlingMiddleware<,>));
            options.UseDefaultPipelineBehavior(typeof(ProblemDetailsExceptionHandlingMiddleware<,>));
            this.MediationAssemblies.ToList().ForEach(a => options.ScanAssembly(a));
        });
        this.Services.AddValidatorsFromAssemblies(this.ValidationAssemblies, ServiceLifetime.Transient);
    }

}

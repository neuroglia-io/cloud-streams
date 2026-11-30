# Upgrading Cloud Streams

From 1.0, Cloud Streams follows [semantic versioning](https://semver.org/): a minor or patch release never breaks the API, the resources, the configuration or the chart, and a major one says here what it breaks and how to upgrade. The one exception is 1.1, released shortly after 1.0, which made deferred acknowledgements opt-in: see below.

- [1.0 to 1.1](#10-to-11)
- [0.x to 1.0](#0x-to-10)
- [Within 0.x](#within-0x)

## 1.0 to 1.1

### Deferred acknowledgements are opt-in

Up to 1.0, a subscriber that responded `202 Accepted` to a subscription that tracks an offset deferred its acknowledgement: delivery was suspended until it called the acknowledgement endpoint back, and the subscription was faulted if it never did. Many subscribers answer `202` to mean that they took the event over, e.g. ingestion endpoints, and got stuck.

From 1.1, `202 Accepted` is a success like any other, unless the subscription, or its broker, opts in:

```yaml
spec:
  subscriber:
    ack:
      mode: deferred     # or, on the broker, for all its subscriptions: spec.dispatch.ack.mode
```

- **Subscribers that call back:** set `mode: deferred` on their subscriptions, or on their broker, **before upgrading**. Otherwise, their `202` acknowledges the event, the offset moves past it, and an event their processing later fails is not redelivered.
- **Subscribers that answer `202` to mean "done":** nothing to do. A subscription suspended, or faulted, by such a subscriber under 1.0 forgets its pending acknowledgement when it restarts, and redelivers that event, which is now acknowledged. A faulted subscription is resumed as usual, e.g. with `kubectl cloud-streams resume`.
- **Helm 4:** upgrading a Kubernetes-mode release of 1.0.0 with Helm 4, which applies objects server-side, failed with a conflict with the `clusterrole-aggregation-controller` on the `.rules` of the `<release>-broker` and `<release>-addressable-resolver` ClusterRoles. The chart of 1.1 no longer declares the rules of aggregated ClusterRoles, which the controller owns.
- **Refused combinations:** `mode: deferred` with `batch`, `ordering`, a subscription without `stream`, or a subscriber of another transport than HTTP, and `mode: immediate` with a `timeout`.

## 0.x to 1.0

### Upgrade to the last 0.x release first

1.0 drops the migrations that 0.x releases ran when they started. **Upgrade to 0.101 or later first**, and let its gateways, brokers and API start once, then upgrade to 1.0. A deployment that skips that step:

- **Lists no partitions** until events are published to them again: the partition index is no longer backfilled from the `cloud_events_partition_*` projections of earlier versions.
- **Loses track of resources stored as cluster resources** by the versions that predate namespaces: they're no longer moved to the `default` namespace.

Once upgraded, the `cloud_events_partition_*`, `cloud_events_by_source`, `cloud_events_by_subject` and `cloud_events_by_causation_id` projections are unused, and can be stopped and deleted from KurrentDB.

Events stored without a namespace, by the versions that predate namespaces, keep belonging to the `default` namespace: they can't be migrated, since streams are append-only. Durations stored in the object form of early versions, e.g. `{ "seconds": 30 }`, are still read.

### The events API moved

The endpoints of the cloud events moved under the resource API, where the path names the namespace, as it does for resources. The old paths are no longer served.

| Before | Now |
|---|---|
| `GET /api/core/v1/cloud-events/stream?namespace={namespace}` | `GET /api/resources/v1/namespaces/{namespace}/cloudevents/stream` |
| `GET /api/core/v1/cloud-events/stream` (the whole stream) | `GET /api/resources/v1/cloudevents/stream` |
| `GET /api/core/v1/cloud-events/stream/read`, `.../activity` | `GET /api/resources/v1/namespaces/{namespace}/cloudevents/stream/read`, `.../activity`, or `/api/resources/v1/cloudevents/stream/...` for the whole stream |
| `GET /api/core/v1/cloud-events/search` | `GET /api/resources/v1/namespaces/{namespace}/cloudevents/search`, or `/api/resources/v1/cloudevents/search` for the whole stream |
| `GET /api/core/v1/cloud-events/trace?id=...&namespace={namespace}` | `GET /api/resources/v1/namespaces/{namespace}/cloudevents/trace?id=...` |
| `GET /api/core/v1/cloud-events/partitions/{type}?namespace={namespace}`, `.../metadata`, `.../byId` | `GET /api/resources/v1/namespaces/{namespace}/cloudevents/partitions/{type}`, `.../metadata`, `.../byId` |
| `POST /api/core/v1/cloud-events/publish` | `POST /api/resources/v1/cloudevents/publish` |

- **The `namespace` query parameter** of these endpoints is refused with `400 Bad Request`, problem type `https://cloud-streams.io/problems/namespace-in-query`, rather than ignored: the whole stream is only read by the paths without a namespace, which require access to the whole cluster.
- **Paths that serve nothing:** a request to a path of the API that serves nothing, e.g. one of the old paths, is answered with `404 Not Found`, problem type `https://cloud-streams.io/problems/not-found`, rather than with the dashboard's page.
- **Unchanged:** ingestion (`POST /api/events/pub`), the resource API, the CloudEvents Subscriptions API (`/api/cloudevents/v1/...`), the hubs (`/api/ws/...`), MCP (`/mcp`), and the aggregated API the kubectl plugin uses.
- **The API client** (`CloudStreams.Core.Api.Client`) and the dashboard use the new paths: upgrade them together with the gateways. `CloudStreamsCoreApiClient.CloudEventsApiPath` is now the path of the whole stream, and `GetCloudEventsApiPath(namespace)` the path of a namespace.

### Removed settings

- **`Authentication:Dashboard:RequiredRoles`**, deprecated in 0.x, is removed. A process configured with it refuses to start, rather than ignore it, since a configuration without any other role would otherwise grant administration to every signed-in user. Move its roles to `Authentication:Dashboard:Roles:Admins`.

### For library consumers

- `ICloudEventStore.ListPartitionIdsAsync`, which read the projections of earlier versions, is removed: list partitions with `IPartitionIndex`, or the `ListEventPartitionIdsQuery`.
- `IPartitionIndex.IsInitializedAsync` and `MarkInitializedAsync` are removed, with the `PartitionIndexInitializer` that used them.
- `ListEventPartitionIdsQueryHandler` and `ListEventPartitionsQueryHandler` require an `IPartitionIndex`.

## Within 0.x

The changes below happened during 0.x. A deployment upgraded to the last 0.x release has gone through them already.

### Knative interoperability

- **Validation messages:** a subscriber must set exactly one of `endpoint`, `sink` and `ref`, and a dead-letter policy at most one of them, with new messages.
- **The `<release>-broker` ClusterRole** is aggregated: its own rules moved to `<release>-broker-rules`. Edit that one, or add a ClusterRole labelled `cloud-streams.io/aggregate-to: <release>-broker`.
- **`CloudEventHttpBinding`** moved from `CloudStreams.Gateway.Application.Services` to `CloudStreams.Core.Transports.Services`, since brokers read replies with it.

### Roles

`Dashboard:RequiredRoles` was deprecated, and its roles treated as admin roles. The `DashboardPolicy` authorization policy was replaced by `ReadPolicy`, `OperatePolicy` and `AdministerPolicy`. The dashboard resumes and replays subscriptions with the endpoints of the same release, so it requires a gateway of the same version.

### Exposure

`spec.workload.managementApi` and `spec.workload.ingress` were replaced by `spec.workload.endpoints.management.enabled` and `spec.workload.endpoints.public.ingress`. The chart's `gateway.managementApi`, `gateway.ingress` and `gateway.managementIngress` were replaced by `gateway.endpoints`. The management endpoint, enabled by default for the gateways the chart deploys and for the API, moved from their public port to port 8081, so the dashboard is no longer reachable on port 80 of their service.

### Transports

`spec.subscriber.uri` became `spec.subscriber.endpoint`, and `spec.deadLetter.uri` became `spec.deadLetter.endpoint`: both accept an address as before. The `channels` of a gateway's ingestion policy became its `feeds`, whose publisher is `feed:{name}`. The `credentials` query parameter of addresses, and the `CloudStreams:Transports:Credentials` configuration, were replaced by authentication policies and secrets. Subscriptions stored by an earlier version must be updated, e.g. by renaming `uri` to `endpoint` and applying them again: until they are, their deliveries fail, and are retried, as they have no endpoint.

### Namespaces

Upgrading from a version without namespaces was automatic, but changed a few things:

- Every existing resource was moved to the `default` namespace at startup, and the resource definitions were updated.
- New projections index events by namespace (`cloud_events_by_namespace` and `cloud_events_by_namespaced_*`), and partitions by type and correlation id no longer rely on KurrentDB's `$by_event_type` and `$by_correlation_id` system projections. The `cloud_events_by_source`, `cloud_events_by_subject` and `cloud_events_by_causation_id` projections are no longer used, and can be stopped and deleted from KurrentDB.
- Events published before the upgrade have no `$namespace` metadata, and belong to the `default` namespace.
- A subscription without partition consumes `$by-namespace-{namespace}` rather than the whole stream, and partition streams were renamed: offsets recorded in `status.stream.ackedOffset` refer to the old streams. Replay subscriptions that track an offset, or recreate them with the offset to start from.
- Dead letter streams are named after the namespace and name of their subscription.
- Secrets stored with the earlier layouts became shared secrets, readable by the `default` namespace only, unless `SharedWith` says otherwise.
- The `stream` label of the subscription lag metric is the name of the stream consumed, e.g. `$by-namespace-default`, instead of `All`.
- The resource API, the acknowledgement endpoints and the URIs the broker advertises in the `cloudstreams-ack-uri` header include the namespace. The CloudEvents Subscriptions API is also served at `/api/cloudevents/v1/namespaces/{namespace}/subscriptions`.

### Partition index

Partition ids moved from KurrentDB projections, whose state grows with every partition until it reaches KurrentDB's maximum projection state size, to an index in Redis, backfilled once from those projections. The `cloud_events_partition_*` projections are no longer used afterwards, and can be stopped and deleted from KurrentDB.

### Parallel delivery

Parallel delivery used to deliver a page at a time, so that a key being retried held back every other key until the next page. It no longer does.

### Filters

Filters that use `all`, `any` or `not` used to become runtime expressions. Subscriptions stored by earlier versions keep theirs, which still work as before; they become CloudEvents SQL filters when they're next submitted through the API.

### MCP

Earlier versions served the legacy SSE transport at `/mcp/sse`, which is no longer served, since it has no backpressure. Point agents at `/mcp`.

### EventStoreDB to KurrentDB

EventStoreDB was renamed KurrentDB. Cloud Streams uses the KurrentDB client, and is tested against KurrentDB 26.0. The settings are renamed after it. Their values can stay as they are: the client accepts `esdb://` connection strings as well as `kurrentdb://` ones.

| Before | Now |
|---|---|
| `ConnectionStrings:eventstore` (`ConnectionStrings__eventstore`) | `ConnectionStrings:kurrentdb` (`ConnectionStrings__kurrentdb`) |
| chart values `eventstore.connectionString`, `eventstore.existingSecret` and `eventstore.existingSecretKey` | `kurrentdb.connectionString`, `kurrentdb.existingSecret` and `kurrentdb.existingSecretKey`, whose default is now `kurrentdb` |
| the `eventstore` key of the operator's connections secret | `kurrentdb` |
| the `eventstore` health check, in `/healthz` | `kurrentdb` |

**Moving the data:** KurrentDB 26.0 opens an EventStoreDB 24.10 database as it is, but:

- **Ownership:** its image runs as uid `1001`, while EventStoreDB's ran as `1000`. Give the data to `1001` first, e.g. with `chown -R 1001:1001`, or with `fsGroup: 1001` on Kubernetes. Otherwise KurrentDB can't open it and, rather than failing, logs that access was denied and starts an empty database inside its container.
- **Location:** it reads its data from `/var/lib/kurrentdb` instead of `/var/lib/eventstore`.
- **Options:** environment variables take the `KURRENTDB_` prefix instead of `EVENTSTORE_`.

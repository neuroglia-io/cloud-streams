<p align="center">
  <img src="assets/logo-typing.png" height="350px" alt="Logo"/>
</p>
<hr>

## Contents

- [About](#about)
	+ [Features](#features)
	+ [Benefits](#benefits)
- [Documentation](#documentation)
	+ [Fundamentals](#fundamentals)
	+ [Getting started](#getting-started)
	+ [Kubernetes-native mode](#kubernetes-native-mode)
	+ [Knative](#knative)
	+ [Delivery and retries](#delivery-and-retries)
	+ [Namespaces](#namespaces)
	+ [Authentication](#authentication)
	+ [Transports](#transports)
	+ [Retention](#retention)
	+ [Monitoring](#monitoring)
	+ [API Reference](#api-reference)
- [Contributing](#contributing)
	+ [How to contribute](#how-to-contribute)
	+ [Types of contributions](#types-of-contributions)
	+ [Code of conduct](#CODE_OF_CONDUCT)
	+ [Get in touch](#get-in-touch)
	+ [Let's build together](#lets-build-together)
## About

Cloud Streams is a cloud-native tool that empowers users to capture and process [cloud events](https://cloudevents.io/) in real-time, enabling event-driven architectures that are both scalable and efficient. With Cloud Streams, you can customize how you stream, filter, partition, and mutate the [cloud events](https://cloudevents.io/) you consume using declarative rules, giving you full control over how your data is processed and consumed.

As event-driven architectures have become more popular, so too have the challenges associated with building and managing them, especially when dealing with large volumes of data. This is where Cloud Streams comes in. This powerful and straightforward tool provides a simple and effective way to capture, process, and route cloud events in real-time, allowing you to create event-driven architectures that are both flexible and reliable.

### Features

- **Streaming**: Cloud Streams allows users to stream cloud events in real-time, ensuring that all relevant data is captured and processed as soon as it becomes available. This feature is especially useful for applications that require real-time data processing, such as financial trading or IoT applications.
- **Filtering**: Cloud Streams provides powerful filtering capabilities, allowing users to filter cloud events based on declarative rules, in CloudEvents SQL, on attributes or with jq expressions. This ensures that only relevant data is captured and processed, reducing processing time and improving overall system performance.
- **Persistence**: Cloud Streams ensures that all consumed cloud events are persisted, guaranteeing that data is not lost and will eventually be delivered to the appropriate consumers. This feature is especially useful for mission-critical applications where data loss is not acceptable.
- **Routing**: Cloud Streams provides flexible routing capabilities, allowing users to route cloud events based on declarative rules. This ensures that data is sent to the correct consumers, reducing data processing errors and improving system efficiency.
- **Transports**: Cloud Streams delivers cloud events over HTTP, to Kafka topics, NATS subjects, AMQP exchanges, Amazon SQS queues and SNS topics, Google Cloud Pub/Sub topics, Azure Service Bus queues and topics, and other Cloud Streams instances, and consumes them over HTTP and from Kafka topics, NATS subjects, AMQP queues, SQS queues, Pub/Sub subscriptions, Service Bus queues and subscriptions, and PostgreSQL outboxes and changes.
- **Knative**: Knative sources and triggers deliver to Cloud Streams gateways, subscriptions deliver to Knative Services, Brokers and Channels by reference, and subscribers may reply with cloud events, as Knative subscribers do.
- **Signed deliveries**: Cloud Streams signs the deliveries of the endpoints that ask for it following the Standard Webhooks specification, so that subscribers can verify them with off-the-shelf libraries, and its gateways verify the signatures of their publishers the same way.
- **Mutations**: Cloud Streams offers the capability to modify incoming events prior to sending them to subscribers, which allows for backward compatibility and the ability to remove or transform sensitive data.
- **Fault Tolerance**: Cloud Streams provides fault tolerance by implementing atomic, configurable retry policies that enable brokers to resend missed events to a consumer that was previously unavailable or that responded with a non-success status code. This ensures that all missed events are eventually received by the consumer in the order they were originally posted. The retry policy enables potential errors to be fixed at the consumer level, without the risk of losing data.
- **Playback**: Cloud Streams provides playback capabilities, allowing users to play back previously captured cloud events. This can be useful for debugging, testing, or catastrophic recovery purposes. With this feature, users can recover from system failures or data corruption by replaying previously captured events.

### Benefits

- **Scalability**: Cloud Streams is designed to be highly scalable, allowing users to process large volumes of data with ease. This makes it an ideal solution for applications with rapidly changing data requirements.
- **Flexibility**: Cloud Streams provides flexible filtering and routing capabilities, allowing users to customize the way their data is processed and consumed. This ensures that users can adapt to changing data requirements quickly and easily.
- **Efficiency**: Cloud Streams' filtering and routing capabilities improve data processing efficiency, reducing the time and resources required to process data. This can lead to significant cost savings over time.
- **Reliability**: Cloud Streams is designed to be highly reliable, ensuring that data is captured, processed, and consumed accurately and efficiently. This makes it an ideal solution for mission-critical applications.
- **Historical Data Access**: Cloud Streams provides historical data access capabilities, allowing users to access previously captured cloud events. This can be useful for analyzing historical data, as well as for replaying events for debugging, testing, or catastrophic recovery purposes. With this feature, users can recover from system failures or data corruption by accessing previously captured events.
- **Easy to Integrate**: Cloud Streams is extremely easy to integrate in existing solutions. As a matter of fact, producers can publish events to Cloud Streams simply by POSTing Cloud Events, using the [structured content mode](https://github.com/cloudevents/spec/blob/v1.0.2/cloudevents/bindings/http-protocol-binding.md#32-structured-content-mode), to a specific gateway. Consumers, on the other hand, only need to have an endpoint that can accept cloud events sent over HTTP using the [structured content mode](https://github.com/cloudevents/spec/blob/v1.0.2/cloudevents/bindings/http-protocol-binding.md#32-structured-content-mode). That's it. All the configuration, and control, is offloaded to Cloud Streams resources such as subscriptions.

### Want to know more?

Then take a look at our [wiki](https://github.com/neuroglia-io/cloud-streams/wiki)📚, or start a new discussion/issue!

<hr>

*Solution overview:*

<img src="assets/solution-overview.png" alt="Solution overview"/>

## Documentation

### Fundamentals

CloudStreams is a platform that implements [resource-oriented architecture (ROA)](https://github.com/neuroglia-io/cloud-streams/wiki/Fundamentals#resources) to allow users to customize the behavior and configuration of event processing. Similar to Kubernetes Custom Resources, CloudStreams resources enable users to define specific configurations without modifying the underlying system. These resources serve as templates for various aspects of event handling within the CloudStreams ecosystem, offering flexibility to tailor event processing to specific architectural needs.

[Cloud Events](https://github.com/neuroglia-io/cloud-streams/wiki/Fundamentals#cloud-events) are a standardized format used by CloudStreams to represent events in cloud environments. They encapsulate essential information about an event, such as its type, source, and data, fostering interoperability and seamless integration across different cloud services.

[Streams](https://github.com/neuroglia-io/cloud-streams/wiki/Fundamentals#streams) in CloudStreams are ordered, append-only collections of events, providing comprehensive auditing and enabling efficient event handling. Events are automatically [partitioned](https://github.com/neuroglia-io/cloud-streams/wiki/Fundamentals#partitions) based on attributes like source, type, and subject, allowing for scalable and responsive architectures.

CloudStreams [subscriptions](https://github.com/neuroglia-io/cloud-streams/wiki/Fundamentals#subscriptions) empower users to configure event dispatching based on partitions, filters, and mutations. This fine-grained control optimizes event-driven applications by ensuring that relevant events are efficiently processed and delivered to consumers based on specific criteria.

*Please view the [wiki](https://github.com/neuroglia-io/cloud-streams/wiki/Fundamentals)📚 for additional information.*

### Getting started

The easiest way to start the solution is using Docker Compose.

To do this, clone the repository:

```shell
git clone https://github.com/neuroglia-io/cloud-streams.git
```

Navigate to the resulting `/cloud-streams/` directory, then run the following command:

```shell
docker compose -f "deployments/docker-compose/docker-compose.yml" up --build
```

This development stack authenticates nothing, and runs KurrentDB without TLS. To run it secured, add the secure overlay:
- KurrentDB runs over TLS, with certificates generated on first start, and requires credentials.
- Users sign in to the dashboard through Keycloak, at `http://localhost:8180`, as the `demo` user.
- Publishers must send an `X-Api-Key` header.

The overlay reads its secrets from the environment, and never stores them in the repository:

```shell
export KURRENTDB_ADMIN_PASSWORD=... KEYCLOAK_ADMIN_PASSWORD=... CLOUDSTREAMS_DEMO_PASSWORD=... CLOUDSTREAMS_INGESTION_API_KEY=...
docker compose -f "deployments/docker-compose/docker-compose.yml" -f "deployments/docker-compose/docker-compose.secure.yml" up --build
```

#### Kubernetes

A Helm chart, published with every release, deploys gateways and brokers. KurrentDB and Redis are not part of it: point it at existing ones.

```shell
helm install cloud-streams oci://ghcr.io/neuroglia-io/charts/cloud-streams --version <release> \
  --set kurrentdb.connectionString='kurrentdb://kurrentdb:2113?tls=false' \
  --set redis.connectionString='redis:6379'
```

- **Kubernetes mode:** with `resources.store=kubernetes`, resources are Kubernetes custom resources, and an operator deploys gateways and brokers from them (see [Kubernetes-native mode](#kubernetes-native-mode)). The settings below describe the default, Redis mode.
- **Defaults:** 2 replicas of each, non-root containers listening on 8080, pod disruption budgets, and probes on `/healthz/live` and `/healthz`.
- **Namespaces:** by default, one gateway and one broker serve the `default` namespace. `gateways` and `brokers` list instead the gateways and brokers to deploy, each with its `name` and `namespace`, and any setting of `gateway` or `broker` to override, e.g. `gateways: [ { name: orders, namespace: tenant-a, replicaCount: 3 } ]` (see [Namespaces](#namespaces)). Each gets its own deployment, service and pod disruption budget, named `<release>-cloud-streams-gateway-<namespace>-<name>`.
- **Connection strings:** they are kept in a secret. Pass `kurrentdb.existingSecret` and `redis.existingSecret` to use secrets of your own instead.
- **Endpoints:** `gateway.endpoints` takes the shape of a gateway resource's `spec.workload.endpoints` (see [Exposure](#exposure)):
  - **Public:** ingestion, acknowledgements and health checks, served on `gateway.port` and the service's port 80.
  - **Management:** the management API and the dashboard, on `gateway.endpoints.management.port` (8081), never on the public port. `gateway.endpoints.management.enabled=false` turns it off on ingestion-only gateways.
  - **Exposure:** each endpoint is exposed by a Gateway API HTTPRoute (`httpRoute`), an ingress (`ingress`), both, or only through the service, e.g. the public endpoint on a public Kubernetes Gateway and the management one on an internal ingress class.
- **Retention:** `retention.maxAge` and `retention.maxCount` set the policy described under [Retention](#retention).
- **Other settings**, such as authentication, are environment variables, set with `gateway.env` and `broker.env`, e.g. `{ name: Authentication__Dashboard__Enabled, value: "true" }`.
- **Secrets** of authenticated endpoints are read by the providers `secrets.providers` lists (see [Transports](#transports)). `secrets.files` mounts Kubernetes secrets for the `file` provider. `secrets.kubernetes.rbac` lets the `kubernetes` provider read the release namespace's secrets. `secrets.vault` configures the `vault` provider. `secrets.sharedWith` lists the namespaces that may read shared secrets. Pods only mount their service account token when a provider needs it.

See [values.yaml](deployments/helm/cloud-streams/values.yaml) for every setting.

#### Upgrading from EventStoreDB

EventStoreDB was renamed KurrentDB. Cloud Streams now uses the KurrentDB client, and is tested against KurrentDB 26.0.

**Breaking changes:** the settings are renamed after it. Their values can stay as they are: the client accepts `esdb://` connection strings as well as `kurrentdb://` ones.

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

Now that everything is up and running, you can start publishing cloud events using POST requests on the gateway's ingestion endpoint, at `http://localhost:8080/api/events/pub`:

```shell
curl -X 'POST' \
  'http://localhost:8080/api/events/pub' \
  -H 'accept: */*' \
  -H 'Content-Type: application/cloudevents+json' \
  -d '{
  "id": "1234567890",
  "specversion": "1.0",
  "source": "https://foo.bar.com",
  "type": "bar.foo",
  "subject": "foobar",
  "dataschema": "string",
  "data": {
    "foo": "bar"
  }
}'
```

You can start consuming cloud events by creating a new subscription, which can be done via [Dashboard](http://localhost:8080/subscriptions), or by executing a simple POST request:

```shell
curl -X 'POST' \
  'http://localhost:8080/api/resources/v1/namespaces/default/subscriptions?dryRun=false' \
  -H 'accept: text/plain' \
  -H 'Content-Type: text/json' \
  -d '{
  "metadata": {
    "name": "my-subscription"
  },
  "spec": {
    "subscriber": {
      "endpoint": "https://webhook.site/00000000-0000-0000-0000-000000000000"
    },
	"stream":{
	  "offset": 0
	}
  }
}'
``` 

The preceeding sample creates a new subscription to all events (no partition has been defined and no filter has been set). Because we have defined the stream offset at '0', when will start receiving all events ever published, even the ones published before the creation of the subscription. 

Note that, by default, subscriptions will only process cloud events published **after** their creation.

*For more information on subscriptions, please check the [wiki](https://github.com/neuroglia-io/cloud-streams/wiki/Fundamentals#subscriptions)📚.*

<hr>

The `Dashboard UI` is served by the `gateway` and is reachable at [http://localhost:8080](http://localhost:8080/).

The `Swagger UI`, also served by the `gateway`, is reachable at [http://localhost:8080/api/doc](http://localhost:8080/api/doc).

### Kubernetes-native mode

Resources are stored in Redis by default, which lets Cloud Streams run anywhere. On Kubernetes, they can be Kubernetes custom resources instead, managed with `kubectl`, GitOps tools and Kubernetes RBAC, as well as with the API and the dashboard (see #274).

**Architecture.**

| Component | Deployed by | Role |
|---|---|---|
| CustomResourceDefinitions | the chart's `crds/`, then the operator | the kinds of Cloud Streams: gateways, brokers, subscriptions, sinks, feeds and schemas |
| Operator (`cloud-streams-operator` image) | the chart, 2 replicas | deploys a gateway or a broker from its resource, reports its conditions, and validates resources with an admission webhook. One replica, elected with a `Lease`, reconciles; every replica serves the webhook |
| API | the chart | a gateway that serves the management API and the dashboard, for every namespace or for those of `api.namespaces` |
| Gateways and brokers | the operator, from their resources | each runs in the Kubernetes namespace of its resource, with rights in that namespace only |
| KurrentDB and Redis | you | Redis still holds the partition index, the deduplication keys, the rate limits and the leases of the subscriptions |

**Installation.** Kubernetes 1.30 or later is required.

```shell
helm install cloud-streams oci://ghcr.io/neuroglia-io/charts/cloud-streams --version <release> -n cloud-streams --create-namespace \
  --set resources.store=kubernetes \
  --set kurrentdb.connectionString='kurrentdb://kurrentdb:2113?tls=false' \
  --set redis.connectionString='redis:6379' \
  --set gateways[0].name=orders,gateways[0].namespace=tenant-a \
  --set brokers[0].name=orders,brokers[0].namespace=tenant-a
```

- **Declared gateways and brokers:** `gateways` and `brokers` declare resources, which the operator creates once, with their namespaces, when they're missing. It never updates nor deletes them, so that they may be changed with `kubectl` or the dashboard. One deleted with `kubectl` isn't created again, unless its declaration changes: the operator records the declarations it created in the `<release>-operator-declarations` ConfigMap. An item's `replicaCount`, `resources`, scheduling settings and `endpoints` become the `workload` of its spec, and its `spec` is the rest of it.
- **Certificates of the webhook:** by default, the operator issues them with a CA of its own, stores them in the `<release>-operator-tls` secret, sets the webhook's CA bundle, and rotates them before they expire, without downtime. With `operator.webhook.certManager.enabled`, cert-manager issues them instead, with `operator.webhook.certManager.issuerRef` or a self-signed issuer, and its CA injector sets the bundle. GitOps tools should ignore the `caBundle` of the `ValidatingWebhookConfiguration`, which the chart doesn't set.
- **Defaults of the workloads:** `operator.workloads.gateway` and `operator.workloads.broker` set the replicas, resources, ingress class and environment variables of the workloads the operator deploys, e.g. to configure authentication.
- **Not supported in this mode:** `secrets.files`, and the `env`, `envFrom` and `fullnameOverride` of the items of `gateways` and `brokers`. The chart refuses them.

**Without the chart,** the processes choose the store with their configuration:

```yaml
CloudStreams:
  Resources:
    Store: kubernetes                  # redis (default) or kubernetes
    Kubernetes:
      DefaultNamespace: cloud-streams  # the Kubernetes namespace of the 'default' namespace of Cloud Streams; 'default' by default
      CreateNamespaces: true           # whether creating a namespace of Cloud Streams creates its Kubernetes namespace, or only labels an existing one
      Namespaces: []                   # the namespaces the process serves, by default all of them (see 'Restricted processes' below)
      Context: docker-desktop          # outside of a cluster only: the kubeconfig context, or KubeConfigPath. In a cluster, the pod's service account is used
```

**Workloads.** The operator deploys a gateway or a broker in the Kubernetes namespace of its resource, with objects named `<name>-gateway` or `<name>-broker`:
- **Objects:** a deployment, a service, a pod disruption budget, the ingresses and HTTPRoutes gateways ask for, a service account and its role binding, and a copy of the connection strings. They're owned by the resource: deleting the resource deletes them.
- **`spec.workload`:** sets the replicas, the resources, the node selector, tolerations, affinity and topology spread constraints, and the pods' labels and annotations. `autoscaled` leaves the replicas to an autoscaler (see [Autoscaling](#autoscaling)). For gateways, `endpoints` serves and exposes their endpoints (see [Exposure](#exposure)). The image, the command, the environment and the service account can't be set there: whoever may edit a gateway could otherwise run any code with its rights.
- **Status:** the operator reports `Ready`, `Progressing` and `Degraded` conditions, and the available replicas, which `kubectl get gateways` and the dashboard show, e.g. `kubectl wait --for=condition=Ready gateway/orders -n tenant-a`. It records how they change as events (see *Events* below).
- **External workloads:** a gateway or a broker that creates its own resource annotates it `cloud-streams.io/workload: external`, and the operator doesn't deploy it. The chart's API is one.

```yaml
apiVersion: cloud-streams.io/v1
kind: Gateway
metadata:
  name: orders
  namespace: tenant-a
spec:
  workload:
    replicas: 3
    resources: { requests: { cpu: 250m, memory: 256Mi } }
    endpoints:
      public:
        ingress: { hosts: [ orders.example.com ], tlsSecretName: orders-tls }
```

**Events.** The operator and the brokers record what happens to resources as Kubernetes events, `events.k8s.io/v1`, which `kubectl describe` and `kubectl events` list:

| Recorded by | Of | Events |
|---|---|---|
| the operator, `cloud-streams.io/operator` | gateways and brokers | `Provisioned`, when it creates a declared one. `RollingOut`, for a new generation of the spec. `Ready`, and `NotReady` when it stops being ready other than for a rollout. `ApplyFailed`, at every failed attempt, and the other reasons of the `Degraded` condition, e.g. `ProgressDeadlineExceeded` |
| the brokers, `cloud-streams.io/broker` | subscriptions | `SubscriberUnreachable` and `SubscriberReachable`. `Suspended`, `Faulted` and `Resumed`. `DeadLettered`, `DeadLetterFailed`, and `EventDropped` for a subscription without an offset |

```text
Events:
  Type     Reason                 Age                From                     Message
  ----     ------                 ----               ----                     -------
  Warning  SubscriberUnreachable  3m                 cloud-streams.io/broker  Connection refused (unreachable.tenant-a.svc:80)
  Warning  DeadLettered           2m (x41 over 3m)   cloud-streams.io/broker  Dead-lettered cloud events it failed to deliver, to the subscription's dead letters
```

- **Repeats:** the repeats of an event within 6 minutes are counted by the series of the first one, which is updated at most every 30 seconds. A `DeadLettered` event counts the dead letters of a subscription, which tell the cloud events apart.
- **Rate limit:** an object records at most 25 new events at once, then one every 5 minutes. The others are dropped, and so are those that can't be written: events are a diagnostic, never a reason for a process to fail.
- **Retention:** the API server deletes events after an hour by default (`--event-ttl`). Conditions, metrics and logs are the lasting record.
- **Rights:** the operator and the brokers may create and patch events, a broker in its own namespace only. In Redis mode, none are recorded.

**Admission webhook.** Resources written to Kubernetes directly, e.g. with `kubectl`, are validated by the validators of the API, and refused with the same errors:

```text
Error from server: admission webhook "resources.cloud-streams.io" denied the request: The subscription 'orders' is invalid: Exactly one of 'spec.subscriber.endpoint', 'spec.subscriber.sink' and 'spec.subscriber.ref' must be set
```

- **Namespaces:** resources may only be created in a namespace of Cloud Streams.
- **Availability:** its `failurePolicy` is `Fail` by default, so that no invalid resource is admitted while it's down. The API and the operator validate in process, and aren't intercepted.

**Namespaces.** A namespace of Cloud Streams is a Kubernetes namespace labelled `cloud-streams.io/enabled=true`:
- **Creating** a namespace labels its Kubernetes namespace, or creates it.
- **Deleting** one removes the label, and keeps the Kubernetes namespace.
- **Default namespace:** `resources.kubernetes.defaultNamespace`, by default the release's namespace, is the `default` namespace of Cloud Streams.
- **Restricted processes:** `CloudStreams:Resources:Kubernetes:Namespaces`, e.g. `[ tenant-a, tenant-b ]`, restricts a process to those namespaces, by default all of them. Its API, dashboard, hubs and MCP tools then only show and change their resources, and refuse the others with `403 Forbidden`. The chart's `api.namespaces` sets it for the API, and the operator sets it for the workloads it deploys.
  - **Rights:** the process lists and watches each namespace on its own, never the whole cluster, so it only needs rights in those Kubernetes namespaces, e.g. from a RoleBinding in each. It still reads the CRDs, the schemas and the namespaces it serves.
  - **Default namespace:** it only labels or creates the default namespace if it serves it.

**Kubernetes RBAC.** The chart's ClusterRoles match the roles of Cloud Streams (see [Roles](#roles)). They're aggregated to Kubernetes' own, and bound with a RoleBinding, they grant access to one namespace, as `Namespaced` roles do:

| Role of Cloud Streams | ClusterRole | Aggregated to | Rights on the kinds of Cloud Streams |
|---|---|---|---|
| reader | `<release>-reader` | `view` | get, list and watch |
| operator | `<release>-operator` | `edit` | the reader's, and editing subscriptions, e.g. to suspend or resume them |
| admin | `<release>-admin` | `admin` | every verb |

- **Operations that aren't plain verbs:** skipping an event, replaying from a time, resuming a faulted subscription, and reading or redelivering dead letters. The Kubernetes API server serves them as subresources of the aggregated API, which Kubernetes RBAC authorizes (see *kubectl plugin* below). They're also calls to the management API, which authorizes them with the roles of Cloud Streams.
- **Field-level rights:** Kubernetes RBAC can't restrict the fields a user edits: the `operator` ClusterRole may edit subscriptions as a whole, whereas the API only lets an operator suspend, resume, replay and skip.
- **Components:** each one has only the rights it needs. The API manages the resources of the namespaces it serves. A gateway reads and writes those of its own namespace, and a broker reads its subscriptions, writes their status and records their events. Both read the CRDs, the schemas and the namespaces across the cluster. The operator manages the workloads' objects, and may write, but not read, the secrets of other namespaces, since it copies the connection strings there.

**Secrets.** With the `kubernetes` secret provider, the secrets of a namespace of Cloud Streams are those of its Kubernetes namespace, labelled `cloud-streams.io/secret=true` (see [Transports](#transports)):
- **Own secrets:** a gateway or a broker the operator deploys reads those of its own Kubernetes namespace, with no `cloud-streams.io/namespace` label needed: where a secret lives tells whose it is.
- **Shared secrets:** those of the release's namespace, not labelled with a namespace, are read by the namespaces `secrets.sharedWith` lists, by default `default`. The operator binds the service accounts of their gateways and brokers to the `<release>-shared-secrets` Role, which lets them get the secrets of the release's namespace.
- **Default namespace:** when it's the release's namespace, as by default, its own secrets are told apart from the shared ones with the `cloud-streams.io/namespace: default` label, as in Redis mode.
- **Rights:** the operator only binds a workload to the secrets of its own namespace, and to the shared ones it's allowed. Kubernetes can't restrict reads by label: a gateway may read every secret of its namespace, so keep the others out of the namespaces of Cloud Streams, or use Vault.

**Coordination.**
- **Health monitors:** a single process at a time probes a gateway or a broker, which holds a `Lease` named `cloud-streams-health-<kind>-<name>.<namespace>` in the namespace of the monitored resource. The API and the gateways of that namespace compete for it.
- **Data-protection keys:** the keys that encrypt the dashboard's cookies are kept in the `cloud-streams-data-protection` secret of the process' namespace, shared by the replicas that serve the dashboard.
- **Subscriptions:** broker replicas keep sharing subscriptions with leases in Redis, which Redis is required for anyway: a `Lease` per subscription would cost the API server a write every few seconds per subscription.

**Usage.**

```shell
kubectl get gateways,brokers -A               # with their readiness and available replicas
kubectl get subscriptions -A                  # with their phase, subscriber state and acknowledged offset
kubectl apply -f subscription.yaml            # the same YAML as the dashboard and the API
kubectl -n orders patch subscription billing --type merge -p '{"spec":{"suspended":true}}'
```

**kubectl plugin.** `kubectl cloud-streams` lists subscriptions with their lag, describes them with their fault and their events, and operates them: it suspends, resumes, skips the event that faulted a subscription, replays it from a time, and reads and redelivers its dead letters. It reads the stream of a namespace too. See [its documentation](src/cli/CloudStreams.Kubectl/README.md) for how to install it, with krew or from the binaries of a release.

```shell
kubectl cloud-streams get subscriptions -n orders           # with their phase, lag and faulted offset
kubectl cloud-streams skip billing -n orders                # the event that faulted it, read from its status
kubectl cloud-streams replay billing -n orders --from 2026-11-28T00:00:00Z
kubectl cloud-streams dead-letters billing -n orders
kubectl cloud-streams trace order-42 -n orders             # where's my event: what each subscription did with it
```

It calls the subresources of the aggregated API `subresources.cloud-streams.io/v1`, which the API serves to the Kubernetes API server, with `api.aggregation.enabled`, true by default in Kubernetes mode:
- **Authentication:** the API server authenticates the user, with any credentials of their kubeconfig, and proxies the request over TLS with its front-proxy client certificate. The API trusts the user that certificate vouches for, and no one else: it reads the CA and the allowed names from the `kube-system/extension-apiserver-authentication` ConfigMap.
- **Authorization:** the API asks the API server, with a SubjectAccessReview, whether the user may `get` what reads, i.e. `subscriptions/health`, `subscriptions/deadletters`, `cloudevents`, `cloudevents/trace` and `asyncapi`, and `create` what acts, i.e. `subscriptions/suspend`, `resume`, `skip`, `replay` and `redeliver`. The reader ClusterRole grants the former, and the operator and admin ClusterRoles both. `kubectl auth can-i` can't name a subresource of a group that serves no parent resource: use `--as` instead, e.g. `kubectl get --raw <path> --as=<user>`. Failures are Kubernetes `Status` objects, as for any resource.
- **Paths:** `/apis/subresources.cloud-streams.io/v1/namespaces/{namespace}/subscriptions/{name}/{subresource}`, and `.../namespaces/{namespace}/cloudevents`, e.g. `kubectl get --raw /apis/subresources.cloud-streams.io/v1/namespaces/orders/subscriptions/billing/health`, or `echo '{}' | kubectl create --raw .../billing/suspend -f -`.
- **Certificates:** the API serves the aggregated API on port 8443, `api.aggregation.port`, with a certificate the operator issues with the CA of its webhook, and sets the CA bundle of the APIService. With `operator.webhook.certManager.enabled`, cert-manager issues it, and its CA injector sets the bundle. The API reloads a renewed certificate without restarting.
- **One per cluster:** the `v1.subresources.cloud-streams.io` APIService is cluster-wide: a single release may enable it.
- **Availability:** while the API is down, the APIService is unavailable. Discovery then warns about its group, and Kubernetes can't finish deleting namespaces, as with any aggregated API, e.g. metrics-server.

**CustomResourceDefinitions.**
- **Source:** they're generated from the definitions of Cloud Streams, and shipped in the chart's `crds/` directory. A test fails if they drift from the definitions. `CLOUDSTREAMS_UPDATE_CRDS=true dotnet test --filter CustomResourceDefinitionTests` regenerates them.
- **Installation:** `helm install` installs them. `helm upgrade` doesn't update them, so the operator does:
  - **Upgrades:** its leader applies the definitions of its version when it starts leading, with server-side apply, so upgrading the operator upgrades them, whichever tool deploys it. Gateways, brokers and declared resources are only reconciled once they're applied, so that no field is pruned.
  - **Versions:** each definition carries the version that applied it, in its `cloud-streams.io/version` annotation. A definition applied by a newer version is kept as it is, so that an older operator, e.g. of another release in the cluster, never removes its fields.
  - **Rights:** the operator may get, create and patch the six definitions of Cloud Streams, and no other. On a cluster where it may not, set `operator.manageCustomResourceDefinitions=false`, and have an administrator run `kubectl apply --server-side --force-conflicts -f deployments/helm/cloud-streams/crds` on every upgrade.
  - **Redis mode:** there's no operator to update them, and nothing uses them: on a cluster where you may not create CRDs, install with `--skip-crds`.
- **Startup check:** gateways, brokers and the API never create nor update them, and fail at startup if they aren't installed.
- **Schemas:** Kubernetes only accepts structural schemas. Fields that can be an address or an object, such as endpoints and feeds, are kept as they are by Kubernetes, and checked by the validators of Cloud Streams. The API and the dashboard keep serving the richer definitions.

**From the Redis mode.** The operator's image copies the namespaces and the resources of Redis into Kubernetes, with their status, so that subscriptions resume from their offsets:
1. Install the CRDs: `kubectl apply --server-side --force-conflicts -f deployments/helm/cloud-streams/crds`.
2. Scale the brokers to 0, so that no offset moves during the copy.
3. Copy the resources, with a kubeconfig whose user may create namespaces and the resources of Cloud Streams. `--dry-run` only tells what would be copied, and resources that already exist are skipped, so the copy may be run again:

   ```shell
   docker run --rm -v ~/.kube:/home/app/.kube:ro ghcr.io/neuroglia-io/cloud-streams-operator:<release> \
     migrate --redis redis.example.com:6379 --context my-cluster --default-namespace cloud-streams
   ```

   The resources of the `default` namespace go to `--default-namespace`, which must be the chart's `resources.kubernetes.defaultNamespace`, by default the release's namespace.
4. Upgrade the release with `resources.store=kubernetes`. The operator then deploys the gateways and brokers of the copied resources: the chart no longer does. In Redis mode, they're marked as deployed outside the operator (`cloud-streams.io/workload: external`): the copy drops that annotation.

### Knative

Cloud Streams works alongside [Knative Eventing](https://knative.dev/docs/eventing/): Knative sources and triggers deliver to its gateways, its subscriptions deliver to Knative's addressable objects, and its subscribers may reply with cloud events, as Knative subscribers do. Nothing of Knative is required to run Cloud Streams. Delivering by reference needs the Kubernetes mode (see [Kubernetes-native mode](#kubernetes-native-mode)).

**Knative to Cloud Streams.** A gateway's ingestion endpoint is a Knative sink. Refer to its service, with the path of the endpoint, which Knative resolves relative to the service:

```yaml
apiVersion: sources.knative.dev/v1
kind: PingSource
metadata:
  name: pings
  namespace: tenant-a
spec:
  schedule: "* * * * *"
  data: '{"message":"ping"}'
  sink:
    ref: { apiVersion: v1, kind: Service, name: orders-gateway }   # the service of the gateway 'orders'
    uri: /api/events/pub
```

- **Any source or trigger:** the same `sink`, or `subscriber` for a trigger, works for every Knative source, e.g. `ApiServerSource`, `KafkaSource` or `SinkBinding`, and for triggers and channel subscriptions.
- **Address:** gateways report where they receive cloud events in their `status.address.url`, as Knative's Addressable duck type does, e.g. `http://orders-gateway.tenant-a.svc.cluster.local/api/events/pub`. Knative can't refer to a gateway as `kind: Gateway` though: it guesses the resource of a kind from its name, as `gatewaies`. Refer to its service, as above, or to that URL with `uri`.
- **Content modes:** Knative delivers in the binary content mode, which gateways accept (see [Ingestion](#ingestion)).

**Cloud Streams to Knative.** A subscriber, a reply destination or a dead-letter destination may be a `ref` to an addressable Kubernetes object of the subscription's namespace, in place of an `endpoint` or a `sink`:

```yaml
apiVersion: cloud-streams.io/v1
kind: Subscription
metadata:
  name: billing
  namespace: tenant-a
spec:
  filter: { type: sql, sql: "type LIKE 'order.%'" }
  subscriber:
    ref: { apiVersion: serving.knative.dev/v1, kind: Service, name: billing }
  deadLetter:
    ref: { apiVersion: eventing.knative.dev/v1, kind: Broker, name: dead-letters }
```

- **Addressable objects:** Knative Services, Brokers, Channels, Sequences and Parallels, any object that reports its address in its `status.address.url`, gateways, and Kubernetes services (`apiVersion: v1`, `kind: Service`), which are delivered to at `http://{name}.{namespace}.svc.{clusterDomain}/`.
- **Resolution:** brokers read the object, and cache its address for 5 seconds. An object that doesn't exist, or reports no address yet, fails the delivery, which is retried as any other, and the subscription's subscriber state tells why, e.g. `Broker.eventing.knative.dev/v1 'default' of the Kubernetes namespace 'tenant-a' is not addressable, or not yet`.
- **Rights:** brokers may read the objects of their namespace that Knative labels addressable. The chart's `<release>-broker` ClusterRole aggregates the ClusterRoles labelled `duck.knative.dev/addressable: "true"`, which Knative ships for its own kinds, and any you add for other kinds. The API, which redelivers dead letters, is bound to `<release>-addressable-resolver`, which aggregates the same.
- **Cluster domain:** `resources.kubernetes.clusterDomain`, `cluster.local` by default, is the domain the addresses of services and gateways end with.
- **Redis mode:** references can't be resolved there. A subscription that uses one keeps failing its deliveries, until it's changed.

**Replies.** A Knative subscriber may respond to a cloud event with another one, which Knative publishes to the broker. A subscriber's `reply` does the same, to any destination:

```yaml
spec:
  subscriber:
    ref: { apiVersion: serving.knative.dev/v1, kind: Service, name: billing }
    reply:
      ref: { apiVersion: cloud-streams.io/v1, kind: Gateway, name: orders }   # or an endpoint, or a sink
```

- **What's a reply:** a response, with a success status code, that carries a structured or a binary cloud event, or a batch of them. Other responses, e.g. empty or plain text, aren't replies. Replies to a gateway go through its validation, authorization and deduplication, as any published cloud event.
- **Failures:** a reply that can't be sent fails the delivery it answers, which is retried, whatever the subscriber's status code: the subscriber then receives the cloud event again. So does an invalid reply, e.g. a structured cloud event without a type, or one larger than 4 MiB.
- **Loops:** a subscription whose filter selects the cloud events its subscriber replies with delivers them to it again. Filter them out, e.g. by type.
- **Scope:** replies are only read from HTTP responses: a subscriber delivered to over another transport, e.g. Kafka, may not have a `reply`. They're read from batched and parallel deliveries too, and from redeliveries. Without a `reply`, responses are ignored, as before.

**Dashboard and kubectl.** The subscription form delivers to an endpoint, a sink or a Kubernetes object, and sends replies elsewhere. `kubectl cloud-streams describe` shows references as kubectl names objects, e.g. `service.serving.knative.dev/billing`, and a subscription's replies.

**Breaking changes:**
- **Validation messages:** a subscriber must set exactly one of `endpoint`, `sink` and `ref`, and a dead-letter policy at most one of them, with new messages.
- **The `<release>-broker` ClusterRole** is aggregated: its own rules moved to `<release>-broker-rules`. Edit that one, or add a ClusterRole labelled `cloud-streams.io/aggregate-to: <release>-broker`.
- **`CloudEventHttpBinding`** moved from `CloudStreams.Gateway.Application.Services` to `CloudStreams.Core.Transports.Services`, since brokers read replies with it.

### Delivery and retries

The broker delivers each event with a `POST` to the subscriber's endpoint (`spec.subscriber.endpoint`, or that of the sink `spec.subscriber.sink` names), or over the transport its scheme selects (see [Transports](#transports)). Any `2xx` response acknowledges the event. For a subscription that tracks a stream offset, the broker then commits `status.stream.ackedOffset` (the offset of the *next* event to deliver) and moves on. Offsets are only committed after a successful delivery, so delivery is **at-least-once**: subscribers should be idempotent.

A delivery fails when the subscriber cannot be reached, responds with a non-success status code, or does not respond within the dispatch timeout. A subscription's mutation is applied by every delivery attempt: a mutation webhook shares the attempt's timeout, and its failures are retried like the subscriber's. Failed deliveries are retried according to `spec.subscriber.retryPolicy`. If the subscription has none, the broker's `spec.dispatch.retryPolicy` applies:

```yaml
spec:
  subscriber:
    endpoint: https://subscriber.example.com/events   # or an endpoint with authentication, or a sink: see Transports
    timeout: PT30S                # per attempt; defaults to the broker's spec.dispatch.timeout, or PT100S
    rateLimit: 10                 # optional maximum number of deliveries per second; must be strictly positive
    retryPolicy:
      statusCodes: [ 429, 503 ]   # status codes to retry; all of them if empty. Connection failures and timeouts are always retried
      backoffDuration:
        type: exponential         # constant | incremental | exponential
        period: PT1S
        exponent: 2
        maxDelay: PT5M            # caps the delay between two attempts; defaults to PT1H
      maxAttempts: 10             # defaults to 5; set to -1 to retry forever
      circuitBreaker:
        breakAfter: 3             # consecutive failures after which delivery pauses...
        breakDuration: PT30S      # ...for this long
```

While a delivery is being retried, the subscriber is reported `unreachable` in `status.subscriber`, and every failed attempt increments the `cloud_streams_broker_delivery_failures_count` metric. The event is never skipped. If the retry policy is exhausted, or the subscriber responds with a status code the policy does not retry, the subscription is faulted (`status.stream.fault`) with a message explaining how to resume, and the offset of the failed event is recorded in `status.stream.faultedOffset`. Resuming the subscription retries the event. `POST /api/resources/v1/namespaces/{namespace}/subscriptions/{name}/skip?offset={faultedOffset}` skips it: it requires the operator role, and returns `409` if the subscription isn't faulted by that event. Setting `spec.stream.offset` to the failed event's offset, or to the next one, does the same. Subscriptions that do not track a stream offset drop the event instead, and carry on, unless they have a dead-letter policy.

#### Dead letters

A subscription with a dead-letter policy sets aside the events it fails to deliver, rather than being faulted or dropping them. That's once the retry policy is exhausted, or when the subscriber responds with a status code the policy doesn't retry. Delivery then carries on with the next event.

```yaml
spec:
  deadLetter: {}                                   # dead letters are stored in the subscription's dead-letter stream
  # deadLetter:
  #   endpoint: https://dead-letters.example.com   # or sent there, as structured cloud events, or to a sink
```

- **Dead-letter stream:** each dead letter records:
  - the event, as it was sent to the subscriber, so mutated if the subscription mutates events;
  - its offset;
  - the reason it couldn't be delivered;
  - when it was dead-lettered.
- **Dead-letter service:** the event is sent with the `cloudstreams-subscription` and `cloudstreams-offset` headers, and the reason, percent-encoded, in `cloudstreams-dead-letter-reason`. The service may itself be another Cloud Streams gateway's ingestion endpoint.
- **If dead-lettering fails:** the subscription is faulted, as it would be without a policy, and the event isn't skipped.
- **Metric:** dead-lettered events are counted by `cloud_streams_broker_dead_letters_count`.

Dead letters are browsed and redelivered with:

```
GET  /api/resources/v1/namespaces/{namespace}/subscriptions/{name}/dead-letters?offset=&length=&direction=   # most recent first by default
POST /api/resources/v1/namespaces/{namespace}/subscriptions/{name}/dead-letters/{offset}/redeliver           # requires the operator role
```

A redelivery delivers the dead letter to the subscriber once, without an acknowledgement token, over its transport and authenticated as its endpoint or sink configures. It answers `502 Bad Gateway` with the subscriber's response if the subscriber refuses it again. The dead-letter stream is a log: redelivering a dead letter doesn't remove it.

#### Replay

Operators replay a subscription with `POST /api/resources/v1/namespaces/{namespace}/subscriptions/{name}/replay`. The subscription delivers every matching event again, from the start of the stream, or from a point in time:

```
POST /api/resources/v1/namespaces/{namespace}/subscriptions/{name}/replay?from=2026-11-25T10:00:00Z
```

- **What the time resolves to:** the first event recorded at or after it, in the stream or partition the subscription consumes. If there's none, it resolves to the next event to be published.
- **Which time is used:** the time at which the gateway recorded the event, which never decreases along the stream, rather than the event's `time` attribute, which its publisher sets.
- **Reading the stream:** reads accept `time` instead of `offset` too. Reading forwards starts at the first event recorded at or after it, and reading backwards at the last one recorded before it. Records carry their `timestamp`.

#### Filters

A subscription delivers every event of its stream or partition, unless its `spec.filter` narrows them down. Filters come in three types:

```yaml
spec:
  filter:
    type: sql                 # CloudEvents SQL, as Knative triggers and the CloudEvents Subscriptions API use
    sql: type LIKE 'order.%' AND (NOT EXISTS region OR region IN ('eu', 'uk'))
  # filter:
  #   type: attributes        # regular expressions, or runtime expressions, that the attributes must all match
  #   attributes: { type: '^order\.', subject: '${ . != null }' }
  # filter:
  #   type: expression        # a jq condition on the whole record, data included
  #   expression: '${ .data.total > 100 }'
```

**CloudEvents SQL** implements version 1.0 of the [CloudEvents SQL Expression Language](https://github.com/cloudevents/spec/blob/main/cesql/spec.md), and passes its conformance tests:
- **Language:** context attributes and extensions by name, `AND`, `OR`, `XOR` and `NOT`, comparisons, `LIKE` with `%`, `_` and `\` escapes, `IN`, `EXISTS`, integer arithmetic, and the functions `LENGTH`, `CONCAT`, `CONCAT_WS`, `LOWER`, `UPPER`, `TRIM`, `LEFT`, `RIGHT`, `SUBSTRING`, `ABS`, `INT`, `BOOL` and `STRING`. Keywords and function names are case-insensitive. Values are cast implicitly as the specification says, e.g. `sequence = 10` compares a string extension as an integer.
- **Errors:** an event only passes the filter if the expression evaluates to `true` without any error. Addressing an attribute the event doesn't have is an error, so check optional attributes with `EXISTS` first: `subject = 'a'` fails for an event without a subject, while `NOT EXISTS subject OR subject = 'a'` passes it. The playground shows each event's errors.
- **Precedence:** `AND`, `OR` and `XOR` share the same precedence, and group to the right, as in the specification's grammar and the Go and Java SDKs: `a OR b AND c` reads `a OR (b AND c)`. Use parentheses when mixing them.
- **Admission:** expressions are parsed when the subscription is admitted. One that doesn't parse, calls a function that doesn't exist, or can't evaluate to a boolean is refused, with the position of the error.
- **Performance:** expressions are parsed once, and `LIKE` patterns are matched without backtracking, in linear time.
- **Data:** like the specification, CloudEvents SQL filters don't read the event's data. Use a jq expression to filter on it.

#### Signed deliveries

An HTTP endpoint can have its deliveries signed, following the [Standard Webhooks](https://www.standardwebhooks.com/) specification, so that the subscriber can tell they come from Cloud Streams and haven't been tampered with. The same applies to the endpoints of dead-letter policies and of sinks:

```yaml
spec:
  subscriber:
    endpoint:
      uri: https://orders.example.com/events
      signing:
        use: orders-webhook   # the secret that holds the 'secret' key, and the 'previous' one while rotating it
```

Every delivery then carries three headers, computed over the exact bytes sent:

| Header | Value |
|---|---|
| `webhook-id` | `{namespace}/{subscription}/{offset}`, or `…/{first}-{last}` for a batch |
| `webhook-timestamp` | When the attempt was made, in seconds since the Unix epoch |
| `webhook-signature` | `v1,` followed by the base64 HMAC-SHA256 of `{id}.{timestamp}.{body}` |

- **Secrets:** a secret is the base64 encoding of 24 to 64 random bytes, optionally prefixed with `whsec_`, e.g. `whsec_$(openssl rand -base64 32)`. It is read from the subscription's namespace, like the secrets of authentication policies. `secret` can also be written in the policy itself, which is not recommended, since anyone allowed to read the resource can see it.
- **Rotation:** while `previous` is set, deliveries carry two signatures, separated by a space. Set the new secret in `secret` and the old one in `previous`, update the subscriber, then remove `previous`.
- **Verifying:** the Standard Webhooks libraries, available for most languages, verify deliveries as they are. They also refuse deliveries whose timestamp is more than 5 minutes off, which bounds how long a captured delivery can be replayed, e.g. in JavaScript:

  ```js
  import { Webhook } from "standardwebhooks";
  const webhook = new Webhook(process.env.SIGNING_SECRET);      // the secret, prefixed with whsec_ or not
  const event = webhook.verify(rawBody, request.headers);       // throws if the signature does not match
  ```

- **Duplicates:** `webhook-id` is sent with every delivery, signed or not. Retries share it, and so does the redelivery of a dead letter, since the subscriber never accepted it: a subscriber that records the ids it has handled can drop duplicates. The deliveries of a replayed subscription share their original ids too. An event redelivered on purpose, with `POST …/subscriptions/{name}/redeliver`, has an id of its own, and a dead-letter service receives `{id}/dead-letter`.
- **Failures:** a secret that can't be read, or isn't valid, fails the delivery, which is retried like any other. Nothing is ever sent unsigned to an endpoint that signs.
- **Other transports:** only HTTP deliveries can be signed. Kafka, NATS and AMQP authenticate their clients themselves.

Gateways can verify the signatures of their own publishers the same way (see [Namespaces](#namespaces)).

#### Batches and parallel delivery

By default, a subscription delivers one event at a time, in the order of its stream, which caps its throughput at one round trip per event. Two opt-in modes raise it. They can't be combined.

```yaml
spec:
  subscriber:
    endpoint: https://subscriber.example.com
    batch:                    # delivers events in batches, as application/cloudevents-batch+json
      maxSize: 100
      linger: PT0.5S          # how long a partial batch waits to fill once the subscription has caught up. Defaults to none
    # ordering:               # or delivers events in parallel, in order per key
    #   key: subject          # the context attribute events are ordered by. Events that don't define it share a key
    #   maxConcurrency: 8     # how many keys are delivered concurrently
    #   maxInFlight: 1000     # how many events may be read and not handled yet
```

**How delivery works in these modes:**
- **Reading:** the broker reads what it delivers from the store, rather than delivering live events as they come.
- **Batches:** a page of the store is one batch. The batch carries the offset of its first event in the `cloudstreams-offset` header, and the subscription's rate limit applies per request.
- **Ordering by key:** each key has its own lane, which delivers its events one at a time, in order, while up to `maxConcurrency` keys are delivered concurrently. The broker reads ahead, and schedules each event on the lane of its key, up to `maxInFlight` events that haven't been handled yet. A key that is slow, or whose delivery is being retried, therefore only holds back its own events: the others keep being delivered, until the oldest unhandled event is `maxInFlight` events behind.

**Offsets and failures:**
- **Committing:** a batch's offset is only committed once every event of the batch has been delivered, dead-lettered or filtered out. In parallel, the committed offset is that of the oldest event that hasn't been handled yet, written once a page of events has been, once nothing is in flight anymore, or at least every second. Either way, the committed offset never moves past an event that hasn't been delivered.
- **After a crash or a fault:** delivery resumes from the committed offset. Delivery remains at-least-once, but events delivered after it, of other keys, are delivered again.
- **Failed batches:** a batch that fails for good is delivered again one event at a time, each with the retry and dead-letter policies. The event at fault is then dead-lettered, or faults the subscription, on its own.
- **Monitoring parallel delivery:** the `cloud_streams_broker_ordering_active_keys`, `cloud_streams_broker_ordering_in_flight` and `cloud_streams_broker_ordering_oldest_age` gauges report, per subscription, how many keys have events to deliver, how many events have been read and not handled yet, and for how long, in seconds, the oldest of them has been. An age that keeps growing means that a key is stuck, and holds back the committed offset.

**Behavior change:** parallel delivery used to deliver a page at a time, so that a key being retried held back every other key until the next page. It no longer does.

**Deferred acknowledgement isn't available in these modes:** `202 Accepted` is a success like any other.

#### Suspension

A subscription can be suspended by setting `spec.suspended` to `true`, for example while its subscriber is under maintenance. While it is suspended:
- it keeps its broker, and its phase is `suspended`;
- nothing is delivered;
- changing its offset takes effect when it is resumed.

The offset of whatever has been delivered is committed when it is suspended. Once `spec.suspended` is set back to `false`, delivery resumes from that offset, and the events published in the meantime are caught up. A subscription that does not track a stream offset misses them.

Operators suspend and resume subscriptions from the dashboard, or with:

```
POST /api/resources/v1/namespaces/{namespace}/subscriptions/{name}/suspend
POST /api/resources/v1/namespaces/{namespace}/subscriptions/{name}/resume     # also clears the fault of a faulted subscription
POST /api/resources/v1/namespaces/{namespace}/subscriptions/{name}/skip?offset=42   # skips the event that faulted it
```

#### Broker replicas

Several replicas of a broker can run side by side, for availability and throughput. A replica only handles a subscription while it holds a lease on it in Redis, so that every subscription is handled by a single replica, and every event is delivered once. Leases are renewed periodically. When the replica that handles a subscription dies, its lease expires and another replica takes the subscription over. A replica that fails to renew a lease in time stops handling the subscription before the lease can be acquired by another one. When a replica stops gracefully, it releases its leases so that others take over immediately.

The replicas share the broker's subscriptions evenly:

- **Fair share:** each replica registers itself in Redis, as long as a lease lasts, and handles at most the amount of subscriptions the broker selects divided by the amount of its replicas that are alive, rounded up. A replica that is added, by hand or by an autoscaler, therefore takes over its share within a renewal interval or two.
- **Handover:** a replica past its share hands the subscriptions it acquired last over, as when it stops: it stops delivering, commits its offsets, and releases the lease, which another replica then acquires. Delivery remains at-least-once, and a deferred acknowledgement pending, kept in the subscription's status, survives the handover.
- **Monitoring:** the `cloud_streams_broker_subscriptions_handled` gauge reports how many subscriptions each replica handles.

```yaml
Leases:                          # e.g. CLOUDSTREAMS_BROKER_LEASES__DURATION=00:00:15
  Enabled: true                  # disabling leases is only safe with a single replica per subscription
  Duration: '00:00:15'           # how long a subscription stays unhandled when the replica that handles it dies
  RenewalInterval: '00:00:05'    # defaults to a third of the duration
  Rebalance: true                # false lets the first replicas to start keep every subscription they acquire
```

#### Autoscaling

Scaling is the concern of an autoscaler, e.g. a [HorizontalPodAutoscaler](https://kubernetes.io/docs/tasks/run-application/horizontal-pod-autoscale/) or [KEDA](https://keda.sh): Cloud Streams gives it what it needs.

- **Ownership of the replicas:** an autoscaled workload must not have its replicas set by whoever deploys it, who would otherwise undo the autoscaler's work at every upgrade or reconciliation. Set `spec.workload.autoscaled: true` on a gateway or a broker in Kubernetes mode, or `autoscaled: true` on the chart's `gateway`, `broker`, or an item of `gateways` and `brokers`. The operator or the chart then never sets the replicas of the deployment, and ignores `replicas` and `replicaCount`. A deployment whose replicas were set before is scaled to one replica until the autoscaler scales it.
- **Signal:** a broker is best scaled on the lag of its subscriptions, the `cloud_streams_broker_subscription_lag` gauge, which its replicas report for the subscriptions they handle. A gateway is best scaled on its CPU, or on the rate of the events it ingests, `cloud_streams_gateway_events_ingested_count`.
- **Limits:** a subscription is handled by one replica at a time, so a broker gains nothing from more replicas than it has subscriptions. Replicas report lag only for the subscriptions they handle, so a broker scaled to zero reports none: keep at least one replica.

For example, with KEDA and a Prometheus that receives the metrics of Cloud Streams (see [`deployments/grafana`](deployments/grafana)), where `job` is the broker's name:

```yaml
apiVersion: keda.sh/v1alpha1
kind: ScaledObject
metadata:
  name: orders-broker
  namespace: tenant-a
spec:
  scaleTargetRef:
    name: orders-broker            # the broker's deployment: '<name>-broker' in Kubernetes mode
  minReplicaCount: 1
  maxReplicaCount: 8               # at most one per subscription
  triggers:
    - type: prometheus
      metadata:
        serverAddress: http://prometheus.monitoring:9090
        query: sum(cloud_streams_broker_subscription_lag{job="orders"})
        threshold: "1000"          # records yet to deliver per replica
```

#### Catch-up and offset commits

A subscription behind the end of its stream, because it starts from an earlier offset, resumes after a fault or after its subscriber was unreachable, catches up by reading the records it missed a page at a time. The next page is read while the current one is delivered. Once caught up, it switches back to live delivery.

After each delivery, the broker commits the offset that follows it to the subscription's status, which is what a broker resumes from after a restart. By default, every delivery is committed at once. Under heavy load, commits can be batched instead, which saves one status write per event. A broker that dies then redelivers the events delivered since its last commit: delivery remains at-least-once. Uncommitted offsets are always written before a delivery is suspended for a deferred acknowledgement, before a subscription is faulted, and when the broker stops handling a subscription. With batching, the `ackedOffset` of the subscription's status, and the lag reported by the health endpoint, can trail actual delivery by up to the configured interval. The `cloud_streams_broker_subscription_lag` metric does not.

```yaml
CatchUp:                         # e.g. CLOUDSTREAMS_BROKER_CATCHUP__PAGESIZE=500
  PageSize: 100                  # records read at once during catch-up
OffsetCommits:                   # e.g. CLOUDSTREAMS_BROKER_OFFSETCOMMITS__BATCHSIZE=100
  BatchSize: 1                   # deliveries committed at once: 1 commits every delivery
  Interval: '00:00:01'           # how long a delivered offset may remain uncommitted, when batching
```

#### Deferred acknowledgement

A subscriber whose processing takes a while doesn't have to hold the connection open, or acknowledge an event it hasn't processed yet. It can defer the acknowledgement by responding `202 Accepted`, and call back once it is done. Every delivery to a subscription that tracks a stream offset carries the headers needed to do so:

| Header | Description |
|---|---|
| `cloudstreams-subscription` | The name of the subscription |
| `cloudstreams-offset` | The offset of the event in the subscription's stream |
| `cloudstreams-ack-token` | An opaque, single-use token identifying this delivery |
| `cloudstreams-ack-uri` | The uri to acknowledge the event at. Only sent when the broker's `spec.dispatch.ack.callbackUri` is set to the gateway's public base uri |

| Subscriber response | Broker behaviour |
|---|---|
| `2xx` other than `202` | The event is acknowledged: the offset is committed and the next event is delivered |
| `202 Accepted` | Delivery is suspended until the subscriber calls back, or the acknowledgement expires |
| non-`2xx` | The delivery failed, and is retried according to the retry policy |

To resolve a deferred acknowledgement, the subscriber calls the gateway:

```
POST /api/resources/v1/namespaces/{namespace}/subscriptions/{name}/ack    { "token": "..." }                  # the event is processed: delivery resumes after it
POST /api/resources/v1/namespaces/{namespace}/subscriptions/{name}/nack   { "token": "...", "reason": "..." } # the event is redelivered
```

Both return `204` on success, and `409` if the token doesn't match a pending acknowledgement (unknown subscription or token, already used, or expired), so as not to reveal which subscriptions exist. A subscriber may call back as soon as it has responded: a token that the broker has yet to record as pending is given a few seconds to become so before being refused. Only a hash of the token is stored in the subscription's status. The token is the only authorization required, so these endpoints are anonymous even when the dashboard requires users to sign in.

An event that isn't resolved within `spec.subscriber.ack.timeout` (broker default `spec.dispatch.ack.timeout`, otherwise `PT5M`) is redelivered. The exception is a subscriber that has never called back: it most likely uses `202` to mean "done", so the subscription is faulted with a message saying to return `200 OK` instead. A pending acknowledgement is stored in `status.subscriber.pendingAck`, so it survives a broker restart. Only one event is ever in flight, so ordering is preserved.

The gateway's own ingestion endpoint (`POST /api/events/pub`) now responds `204 No Content`, since events are persisted by the time it responds. This keeps a subscription that bridges two Cloud Streams instances from suspending on every event. The `cloudstreams-outcome` response header tells whether the event has been `stored`, or `ignored` because the gateway's split-horizon policy detected a loop (`loopAction: ignore`). Ignored events are counted by the `cloud_streams_gateway_events_ignored_count` metric, rather than as rejected.

Published events are validated against the [CloudEvents specification](https://github.com/cloudevents/spec/blob/v1.0.2/cloudevents/spec.md): in particular, the names of extension attributes must only contain lower-case letters and digits. Invalid events are rejected with `400 Bad Request`.

### Namespaces

Namespaces isolate tenants, teams or environments from each other on a single Cloud Streams cluster, like Kubernetes namespaces do:

- **Namespaced resources:** subscriptions, sinks, feeds, gateways and brokers belong to a namespace. Their API is at `/api/resources/v1/namespaces/{namespace}/{plural}`, e.g. `/api/resources/v1/namespaces/tenant-a/subscriptions/orders`. `/api/resources/v1/{plural}` lists, gets and watches those of every namespace the user may read.
- **Cluster resources:** schemas, which every namespace shares, and namespaces themselves, at `/api/resources/v1/namespaces`. Their names must be DNS labels: at most 63 lowercase letters, digits and dashes. A namespace can only be deleted once it holds no resource, and `default` never.
- **The `default` namespace** is created at startup. Resources created without a namespace belong to it.

**One gateway, one namespace.** A gateway process serves a single gateway resource, named by `CLOUDSTREAMS_GATEWAY_NAME` (`default` by default) in the namespace `CLOUDSTREAMS_GATEWAY_NAMESPACE` (`default` by default). It creates that resource, and its namespace, if they do not exist. The events it ingests, from `POST /api/events/pub` or from its feeds, belong to its namespace, which it records in their `$namespace` metadata. That attribute is never delivered to subscribers. Its feeds and their secrets are those of its namespace.

**One broker, one namespace.** A broker process serves a single broker resource, named by `CLOUDSTREAMS_BROKER_NAME` in the namespace `CLOUDSTREAMS_BROKER_NAMESPACE`. It only delivers the subscriptions of that namespace, and only the events of that namespace. Like a gateway, it creates its resource and its namespace if they do not exist. Deploy a broker per namespace that has subscriptions: with the Helm chart, list them under `brokers` (see [Kubernetes](#kubernetes)).

**Events** are stored in a single stream. Each namespace has its own view of it and its own partitions:

| Stream | Events |
|---|---|
| `cloud-events` | every event, of every namespace |
| `$by-namespace-{namespace}` | the events of a namespace, which a subscription without partition consumes |
| `$by-source-{namespace}/{source}`, `$by-type-…`, `$by-subject-…`, `$by-correlation-…`, `$by-causation-…` | the events of a partition of a namespace |

The stream and partition endpoints, and the MCP tools, take a `namespace` query parameter. Without it, they read the whole stream, which requires access to the whole cluster, and partitions of the `default` namespace.

**Roles.** The roles of `Authentication:Dashboard:Roles` (see [Roles](#roles)) grant access to every namespace. `Namespaced` grants a level of access within one namespace, with roles matching a template whose `{namespace}` and `{level}` placeholders are replaced with a namespace and `reader`, `operator` or `admin`:

```yaml
Authentication:
  Dashboard:
    Roles:
      Readers: [ cloud-streams-reader ]          # every namespace
      Admins: [ cloud-streams-admin ]
      Namespaced: 'cloud-streams:{namespace}:{level}'   # e.g. 'cloud-streams:tenant-a:operator'
```

A user granted access to some namespaces only sees those: lists, watches, health and the namespace selector of the dashboard are filtered. Reading the whole stream and managing schemas and namespaces require the corresponding cluster role. `GET /api/auth/user` describes the level granted in each namespace.

**Publishers.** When ingestion is authenticated (see [Publishers](#publishers)), a publisher may publish to a gateway if:

- its token lists the gateway's namespace in the claim named by `Authentication:Ingestion:NamespaceClaimType`, as an array or a space-separated string. Without that setting, tokens may publish to any namespace. With it, a token without the claim may publish to none;
- or its API key is listed under `Authentication:Ingestion:Publishers` with the gateway's namespace among its `Namespaces`, or with no `Namespaces`. Keys listed under `ApiKeys` may publish to any namespace;
- or it is one of the gateway's own publishers, which `spec.ingestion.publishers` declares. Each is identified by exactly one of an API key, read from the secrets of the gateway's namespace, a [Standard Webhooks](https://www.standardwebhooks.com/) signature, made with a secret of the gateway's namespace, or the `subject` and `claims` of its token, and may be bound to `sources`:

```yaml
spec:
  ingestion:
    publishers:
      - name: orders
        apiKey: { use: orders-publisher, header: X-Api-Key }  # or { key: ... }, which is not recommended
        sources: [ 'https://orders.example.com/*' ]
      - name: billing
        subject: billing-service
        claims: { azp: billing }
      - name: payments
        signature: { use: payments-webhook }                  # its 'secret' key, and its 'previous' one while rotating it
```

A signed request carries the `webhook-id`, `webhook-timestamp` and `webhook-signature` headers, as the deliveries of a subscription whose endpoint signs them do (see [Signed deliveries](#signed-deliveries)): a gateway can therefore verify the deliveries of a subscription of another Cloud Streams instance. The signature is computed over the request's body, which the gateway only reads before admitting the publisher if the request is signed. A request whose timestamp is more than 5 minutes off is refused.

A refused publisher gets `401 Unauthorized` or `403 Forbidden`, with problem type `https://cloud-streams.io/problems/unauthorized-publisher` or `.../forbidden-publisher`. Publishing from the dashboard or the MCP tools requires the operator role in the gateway's namespace.

**Secrets.** Each namespace reads its own secrets first, then the shared secrets, if they are shared with it (see [Transports](#transports)):

| Provider | Secrets of a namespace | Shared secrets |
|---|---|---|
| `env` | `CLOUDSTREAMS_SECRETS__NAMESPACES__{NAMESPACE}__{NAME}__{KEY}`, dashes replaced with underscores | `CLOUDSTREAMS_SECRETS__{NAME}__{KEY}` |
| `file` | `{directory}/namespaces/{namespace}/{name}/{key}` | `{directory}/{name}/{key}` |
| `kubernetes` | secrets labelled `cloud-streams.io/namespace={namespace}` | secrets without that label |
| `vault` | `{prefix}/namespaces/{namespace}/{path}` | `{prefix}/{path}` |

Shared secrets are only readable by the namespaces `CloudStreams:Secrets:SharedWith` lists, `[ default ]` by default, or by every namespace with `[ "*" ]`. Secret paths may not contain `.` or `..` segments, nor anything but letters, digits, `-`, `_` and `.`, so that a namespace cannot read the secrets of another one.

**Upgrading** from a version without namespaces is automatic, but changes a few things:

- Every existing resource is moved to the `default` namespace at startup, and the resource definitions are updated.
- New projections index events by namespace (`cloud_events_by_namespace` and `cloud_events_by_namespaced_*`), and partitions by type and correlation id no longer rely on KurrentDB's `$by_event_type` and `$by_correlation_id` system projections. The `cloud_events_by_source`, `cloud_events_by_subject` and `cloud_events_by_causation_id` projections are no longer used, and can be stopped and deleted from KurrentDB.
- Events published before the upgrade have no `$namespace` metadata, and belong to the `default` namespace. They are only indexed by the new projections once these reach them, which may take a while on a large stream.
- A subscription without partition now consumes `$by-namespace-{namespace}` rather than the whole stream, and partition streams are renamed: offsets recorded in `status.stream.ackedOffset` refer to the old streams. Replay subscriptions that track an offset, or recreate them with the offset to start from.
- Dead letter streams are named after the namespace and name of their subscription.
- Secrets stored with the existing layouts become shared secrets, readable by the `default` namespace only, unless `SharedWith` says otherwise.
- The `stream` label of the subscription lag metric is now the name of the stream consumed, e.g. `$by-namespace-default`, instead of `All`.
- The resource API, the acknowledgement endpoints and the URIs the broker advertises in the `cloudstreams-ack-uri` header now include the namespace. The CloudEvents Subscriptions API is also served at `/api/cloudevents/v1/namespaces/{namespace}/subscriptions`.

### Authentication

By default, Cloud Streams does not authenticate requests and relies on the infrastructure (e.g. an ingress) to do so. The dashboard and the event ingestion endpoint (`POST /api/events/pub`) can each be secured independently at the application level. For example, publishers can stay anonymous while users must sign in to the dashboard:

```yaml
Authentication:
  Oidc:
    Authority: https://keycloak.example.com/realms/cloud-streams
    MetadataAddress: ...         # optional: where to fetch the discovery document, when the application reaches the authority at another address than users
    ClientId: cloud-streams-dashboard
    ClientSecret: ...            # optional, for confidential clients; PKCE is always used
    Audience: cloud-streams      # strongly recommended: the audience bearer tokens must have been issued for
    RequireAudience: true        # refuse to start without an audience; otherwise, a warning is logged
    Scopes: [ openid, profile ]
    NameClaimType: preferred_username
    RoleClaimType: roles
  Dashboard:
    Enabled: true                # users sign in with OIDC; the management API, hubs and MCP endpoint also accept bearer tokens
    Roles:                       # optional: without any role, every signed-in user is an administrator
      Readers: [ cloud-streams-reader ]
      Operators: [ cloud-streams-operator ]
      Admins: [ cloud-streams-admin ]
  Ingestion:
    Enabled: false               # when true, publishers must present a bearer token or an API key
    ApiKeys: [ ]                 # keys that may publish events of any source
    Publishers:                  # keys bound to the sources they may publish events of
      - Name: orders
        ApiKey: ...
        Sources: [ 'https://orders.example.com/*' ]
    SourceClaimType: ~           # optionally, the claim that lists the sources a bearer token may publish events of
    ApiKeyHeader: X-Api-Key
```

As with any ASP.NET Core setting, these can be supplied as environment variables, e.g. `Authentication__Dashboard__Enabled=true`. When the dashboard is secured, its session cookie is encrypted with keys stored in Redis, so that every gateway replica can read it. The OIDC client must allow `{gateway}/signin-oidc` as a redirect URI and `{gateway}/signout-callback-oidc` as a post-logout redirect URI. Signing out requires a `POST` to `auth/logout`.

#### Roles

Roles are read from the claim named by `Oidc:RoleClaimType`, and each one includes the ones above it:

| Role | May |
|---|---|
| Reader | get, list and watch resources, read the stream and partitions, export subscriptions and use the read-only MCP tools |
| Operator | also suspend, resume and replay subscriptions, skip the event that faulted them, and redeliver their dead letters, with `POST /api/resources/v1/namespaces/{namespace}/subscriptions/{name}/suspend`, `.../resume`, `.../replay`, `.../skip` and `.../dead-letters/{offset}/redeliver` |
| Admin | also create, replace, patch and delete resources, and patch their status |

A user who has none of the configured roles is denied access (`403`). When no role is configured, every signed-in user is an administrator, as before. The dashboard hides the actions the user may not perform. Acknowledgement endpoints remain anonymous, as the token is their authorization.

**Breaking changes:** `Dashboard:RequiredRoles` is deprecated, and its roles are now treated as admin roles. The `DashboardPolicy` authorization policy is replaced by `ReadPolicy`, `OperatePolicy` and `AdministerPolicy`. The dashboard resumes and replays subscriptions with the new endpoints, so it requires a gateway of the same version.

#### Publishers

By default, any authenticated publisher may publish events of any source. A publisher can instead be bound to the sources it may publish events of:

- **API keys:** a key listed under `Publishers` may only publish events whose source matches one of its `Sources`. Keys listed under `ApiKeys` stay unrestricted, for example for a subscription that bridges another Cloud Streams instance.
- **Bearer tokens:** when `SourceClaimType` is set, a token may only publish events whose source matches one of the patterns the claim lists, as an array or a space-separated string. A token without the claim may publish none.

A pattern must match the whole source, case-sensitively. `*` matches any sequence of characters: `https://orders.example.com/*` matches `https://orders.example.com/eu`, but not `https://orders.example.com.evil.net`. An event whose source is not allowed is rejected with `403 Forbidden`, problem type `https://cloud-streams.io/problems/source-not-allowed`, and counted as rejected for authorization.

Behind a reverse proxy that terminates TLS, the `X-Forwarded-For` and `X-Forwarded-Proto` headers must be honoured, so that cookies are marked `Secure` and redirect URIs use `https`. They are only trusted when sent by a known proxy: loopback by default, otherwise the addresses and CIDR ranges configured below:

```yaml
ForwardedHeaders:
  KnownProxies: [ 10.0.0.12 ]
  KnownNetworks: [ 10.244.0.0/16 ]
  TrustAllProxies: false         # only when the application cannot be reached without going through a proxy
```

#### Exposure

Gateways serve two endpoints:
- **Public:** event ingestion, acknowledgements and health checks.
- **Management:** the management API, i.e. resources, hubs, MCP and the dashboard.

On Kubernetes, the gateways the operator deploys and those the chart deploys serve the management endpoint on a port of its own, never on the public one. Exposing the public endpoint thus never exposes the management one. Each endpoint is exposed by a Gateway API HTTPRoute, by an ingress, by both, or only through the gateway's service. A gateway resource's `spec.workload.endpoints`:

```yaml
spec:
  workload:
    endpoints:
      public:
        httpRoute:
          parentRefs: [ { name: public, namespace: infra } ]   # a Kubernetes Gateway of the cluster
          hostnames: [ events.example.com ]
      management:
        enabled: true                    # false by default
        port: 8081                       # the operator's 'operator.workloads.gateway.managementPort' by default
        ingress:
          className: internal
          hosts: [ streams.internal.example.com ]
          tlsSecretName: streams-internal-tls
```

- **HTTPRoutes:** the operator creates the route, `gateway.networking.k8s.io/v1`, and never the Kubernetes Gateway it attaches to, which belongs to the cluster's gateway controller. On a cluster without the Gateway API, a gateway that asks for a route is `Degraded`, with the reason.
- **Ingresses:** their annotations are set by the operator's configuration only, `operator.workloads.gateway.ingressAnnotations`, since some ingress controllers read configuration snippets from them.
- **Names:** the objects of the public endpoint are named after the workload, e.g. `orders-gateway`, and those of the management endpoint `orders-gateway-management`.
- **The chart:** `gateway.endpoints` takes the same shape for the gateways it deploys, in Redis mode, and for the API, in Kubernetes mode. Its ingresses are described by hosts and paths, and its routes and ingresses may carry annotations.

**Breaking changes:** `spec.workload.managementApi` and `spec.workload.ingress` are replaced by `spec.workload.endpoints.management.enabled` and `spec.workload.endpoints.public.ingress`. The chart's `gateway.managementApi`, `gateway.ingress` and `gateway.managementIngress` are replaced by `gateway.endpoints`. The management endpoint, enabled by default for the gateways the chart deploys and for the API, moves from their public port to port 8081, so the dashboard is no longer reachable on port 80 of their service.

Outside Kubernetes, the management API is kept off the public network in the same way, by serving it on a dedicated port that is not exposed, or by disabling it on ingestion-only replicas:

```yaml
ManagementApi:
  Enabled: true                  # false on ingestion-only replicas
  Port: 8081                     # serve the management API on this port only; listen on it too, e.g. ASPNETCORE_HTTP_PORTS=8080;8081
```

At startup, a `SECURITY` warning is logged whenever the management API is served without authentication, bearer tokens are accepted without audience validation, or forwarded headers are trusted from any client.

The requests Cloud Streams sends on behalf of resources (deliveries to subscribers, mutation webhooks and health checks) are subject to an outbound policy. By default, it only denies link-local addresses, which include cloud providers' metadata services:

```yaml
OutboundRequests:
  AllowedHosts: [ '*.svc.cluster.local', subscriber.example.com ]  # any host if empty
  DeniedNetworks: [ 10.10.0.0/16 ]
  DenyLinkLocal: true
  DenyPrivateNetworks: false
```

### Ingestion

The ingestion endpoint (`POST /api/events/pub`) accepts every content mode of the [CloudEvents HTTP binding](https://github.com/cloudevents/spec/blob/main/cloudevents/bindings/http-protocol-binding.md).

| Mode | Request | Response |
|---|---|---|
| Structured | the body is a cloud event, with `Content-Type: application/cloudevents+json` | `204 No Content` |
| Binary | the body is the event's data, and its context attributes are `ce-` prefixed headers, e.g. `ce-specversion`, `ce-id`, `ce-source`, `ce-type` | `204 No Content` |
| Batched | the body is an array of cloud events, with `Content-Type: application/cloudevents-batch+json` | `200 OK`, with one result per event |

**Binary mode:**
- the `Content-Type` header is the event's `datacontenttype`;
- JSON data is stored as JSON, and text as a string;
- any other data is stored and delivered as `data_base64`.

**Batches:**
- events are ingested one at a time, in order;
- each event is admitted on its own, so an invalid or refused event doesn't prevent the others from being stored;
- each result gives the event's `index`, `id`, `source` and `status`, which is what the gateway would have answered had the event been published alone, plus an `outcome` or a `problem`.

```json
[
  { "index": 0, "id": "1", "source": "https://orders.example.com", "status": 201, "outcome": "stored" },
  { "index": 1, "status": 400, "problem": { "title": "Bad Request", "detail": "The cloud event at index 1 is not a valid cloud event: ..." } }
]
```

Requests in any other format are refused with `415 Unsupported Media Type`.

A gateway's `spec.ingestion` limits the size of requests, deduplicates events, and limits the rate at which they're published:

```yaml
spec:
  ingestion:
    maxRequestBodySize: 1048576     # bytes, larger requests are refused with 413. Defaults to the server's limit (30 MB)
    maxBatchSize: 100               # events per batch, larger batches are refused with 413. Unlimited by default
    deduplication:
      window: PT10M                 # how long a stored event is remembered by its source and id
    rateLimits:
      - partition: publisher        # each publisher, by the name it authenticated with. Anonymous publishers share a limit
        limit: 100
        period: PT1S
      - partition: source           # each source of events
        limit: 1000000
        period: P1D                 # a long period makes the limit a quota
```

**Deduplication:**
- A publisher that retries after a timeout may publish the same event twice. Within the window, an event whose `source` and `id` have already been stored is answered as a success (`204`, with `cloudstreams-outcome: duplicate`), but isn't stored again.
- An event that's still being ingested is answered `503` with `Retry-After`. Retrying tells whether it has been stored.
- An event that fails to be stored, or is refused, isn't remembered.

**Rate limits:**
- Events are counted in fixed windows of each limit's period. The counters are kept in Redis and shared by every replica of the gateway.
- An event beyond any limit is refused with `429 Too Many Requests`, and a `Retry-After` header that tells when its window ends.
- Refused events count against the limits too.

Duplicates are counted by the `cloud_streams_gateway_events_duplicate_count` metric. Rate-limited events are counted as rejected, with the `rate_limit` reason.

### Transports

Besides HTTP, subscribers and dead-letter services can be Kafka topics, NATS subjects, AMQP exchanges, Amazon SQS queues and SNS topics, Google Cloud Pub/Sub topics, Azure Service Bus queues and topics, or other Cloud Streams gateways. Gateways can also consume events from Kafka topics, NATS subjects, AMQP queues, SQS queues, Pub/Sub subscriptions, Service Bus queues and subscriptions, and PostgreSQL databases, called feeds. The scheme of an address selects its transport:

| Transport | Address | Delivers | Consumes |
|---|---|---|---|
| HTTP | `https://orders.example.com/events` | yes | through `POST /api/events/pub` |
| Kafka | `kafka://kafka:9092/orders` | to a topic | from a topic |
| NATS | `nats://nats:4222/orders.placed?jetstream=true` | to a subject | from a subject, wildcards allowed |
| AMQP 0-9-1 (RabbitMQ) | `amqp://rabbitmq/?exchange=orders`, `amqps://` over TLS | to an exchange | from a queue: `amqp://rabbitmq/?queue=orders` |
| Amazon SQS | `sqs://eu-west-1/123456789012/orders` | to a queue, FIFO included | from a queue |
| Amazon SNS | `sns://eu-west-1/123456789012/orders` | to a topic, FIFO included | through the SQS queues it notifies |
| Google Cloud Pub/Sub | `pubsub://my-project/topics/orders` | to a topic | from a subscription: `pubsub://my-project/subscriptions/gateway` |
| Azure Service Bus | `servicebus://orders.servicebus.windows.net/orders` | to a queue or a topic | from a queue, or a topic's subscription: `...?subscription=gateway` |
| Azure Event Hubs | `kafka://orders.servicebus.windows.net:9093/orders?tls=true` | to an event hub, through its Kafka endpoint | from an event hub, through its Kafka endpoint |
| Cloud Streams | `cloudstreams://gateway.example.com` | to another gateway | - |

**Endpoints.** A subscriber, a dead-letter service or a feed is an endpoint: either an address, or an object with an address and how to authenticate to it, after the endpoints of the Serverless Workflow specification.

```yaml
spec:
  subscriber:
    endpoint: https://orders.example.com/events          # an address
---
spec:
  subscriber:
    endpoint:
      uri: kafka://kafka:9092/orders
      authentication:
        basic:
          use: orders-kafka                              # the secret that holds the user name and the password
```

**Sinks and feeds.** An endpoint can also be kept in a resource of its own, which administrators manage. Subscriptions, dead-letter policies and gateways then refer to it by name, so that whoever edits them can deliver to the endpoint, or consume it, but can neither read its credentials nor send them elsewhere. A `Sink` is delivered to, and a `Feed` consumed by gateways:

```yaml
apiVersion: cloud-streams.io/v1
kind: Sink
metadata:
  name: orders-kafka
spec:
  endpoint:
    uri: kafka://kafka:9092/orders
    authentication:
      oauth2:
        authority: https://login.example.com/realms/cloud-streams
        use: orders-kafka-client                         # client.id and client.secret
---
kind: Subscription
spec:
  subscriber:
    sink: orders-kafka                                   # instead of an endpoint
  deadLetter:
    sink: orders-dead-letters
---
kind: Gateway
spec:
  ingestion:
    feeds:
      - legacy-orders                                    # a Feed resource
      - name: payments                                   # a feed of the gateway's own
        endpoint: nats://nats:4222/payments.>?jetstream=true
```

Deleting a sink or a feed in use is allowed. What refers to it then fails to deliver or to consume, visibly: deliveries are retried, dead-lettered or fault the subscription, as with an unreachable endpoint, and the gateway logs that it cannot resolve the feed. A subscription may refer to a sink that does not exist yet, so that resources can be applied in any order.

**Authentication** follows the authentication policies of the Serverless Workflow specification, plus API keys. A policy holds its values, or names the secret that holds them with `use`:

| Policy | Values | Transports |
|---|---|---|
| `basic` | `username`, `password` | HTTP (`Basic` authorization), Kafka (SASL `PLAIN`, or the `mechanism` of the address), NATS, AMQP, PostgreSQL, SQS and SNS (an access key id and its secret access key) |
| `bearer` | `token` | HTTP, Cloud Streams, Kafka (SASL `OAUTHBEARER`), NATS (token), AMQP (as the password, with RabbitMQ's OAuth2 plugin) |
| `apiKey` | `key`, `header` (`X-Api-Key` by default) | HTTP, Cloud Streams, Pub/Sub (the JSON key of a service account), Service Bus (a connection string) |
| `oauth2` | `authority`, `grant` (`client_credentials` or `password`), `client.id`, `client.secret`, `client.authentication`, `scopes`, `audiences`, `username`, `password`, `endpoints.token` (`/oauth2/token` by default) | HTTP, Cloud Streams, Kafka, AMQP, Service Bus (Entra ID, with the scope `https://servicebus.azure.net/.default`) |
| `oidc` | as `oauth2`, whose token endpoint is discovered from the authority's `.well-known/openid-configuration` | HTTP, Cloud Streams, Kafka, AMQP, Service Bus |

OAuth2 and OpenID Connect tokens are obtained by the broker or the gateway, cached, and renewed before they expire.

**Secrets.** A secret is a set of values, whose keys are the names of a policy's properties, e.g. `username` and `password`, or `client.id` and `client.secret`. The values a secret holds take precedence over those of the policy, which may hold the others, such as an OAuth2 authority. Values written in the policy itself are allowed, but not recommended: anyone allowed to read the resource can see them.

```yaml
use: orders-kafka                                  # the first configured provider that has it
use: { vault: cloud-streams/orders-kafka }         # an explicit provider, and its path
```

Secrets are read by the broker (to deliver) or the gateway (to consume), from the providers it is configured with, in order, and cached for a minute, so that rotated secrets are picked up:

| Provider | Reads | What it can read |
|---|---|---|
| `env` | environment variables `CLOUDSTREAMS_SECRETS__{NAME}__{KEY}`, e.g. `CLOUDSTREAMS_SECRETS__ORDERS_KAFKA__PASSWORD` | variables with that prefix |
| `file` | files `{directory}/{name}/{key}`, as Kubernetes mounts secrets; `/var/run/secrets/cloud-streams` by default | files under the directory |
| `kubernetes` | Kubernetes secrets, through the API, with the pod's service account | secrets of its namespace labelled `cloud-streams.io/secret=true` |
| `vault` | the KV secrets engine of HashiCorp Vault, version 1 or 2, authenticated with a token, Kubernetes or an AppRole | what its Vault policy allows |

Names and keys are matched regardless of case, dashes, dots and underscores, which environment variables and file names cannot all contain. By default, only `env` and `file` are enabled:

```yaml
CloudStreams:
  Secrets:
    Providers: [ env, file, kubernetes, vault ]    # the order in which a secret named without a provider is looked for
    CacheDuration: 00:01:00
    File:
      Directory: /var/run/secrets/cloud-streams
    Kubernetes:
      Namespace: cloud-streams                     # the pod's by default
      LabelSelector: cloud-streams.io/secret=true  # empty to read any secret the service account may
    Vault:
      Address: https://vault:8200
      Mount: secret
      KvVersion: 2
      Prefix: cloud-streams                        # prepended to the paths of secrets
      Authentication:
        Method: kubernetes                         # token (VAULT_TOKEN by default), kubernetes or approle
        Role: cloud-streams
```

Whoever can edit a subscription can make the broker send the secrets it can read to an endpoint of their choice. Only grant Cloud Streams the secrets its subscriptions need, or keep endpoints with credentials in sinks, which only administrators manage.

**Parameters,** in the query string of an address:
- **Kafka:**
  - `servers` lists more bootstrap servers, comma-separated.
  - `tls=true` enables TLS. With `basic` authentication, the SASL `mechanism` is `plain` (default), `scram-sha-256` or `scram-sha-512`.
  - For consumption: `group` sets the consumer group (the gateway's name by default), and `offset=latest` skips the events published before the group's first consumption.
- **NATS:**
  - `jetstream=true` waits for JetStream to store each delivered event. Consumption then goes through a durable consumer of the stream that captures the subject, which must exist.
  - `tls=true` enables TLS, and `queue` sets the queue group, the gateway's name by default.
- **AMQP:**
  - The path is the virtual host.
  - `exchange` names the exchange to deliver to, which may be empty for the default exchange. `routingKey` sets the routing key, the event's type by default.
  - `queue` names the queue to consume.
- **Cloud Streams:** the path is that of the other gateway, if it is served under one, and `tls=false` connects over HTTP.
- **PostgreSQL** (feeds only, see [PostgreSQL feeds](#postgresql-feeds)): the path is the database, and `sslmode` is that of PostgreSQL (`disable`, `allow`, `prefer`, `require`, `verify-ca` or `verify-full`).
  - `outbox` names the outbox table to consume, as `[schema.]table`. `keep` names the column to set, rather than deleting rows, `notify` the channel to listen to, and `batch` how many rows to read at once, 100 by default.
  - `publication` names the publication whose changes to capture. `slot` names the replication slot, `cloudstreams_{gateway}_{namespace}_{feed}` by default, and `typeprefix` prefixes the type of the events.

Addresses never carry credentials: one such as `amqp://user:password@rabbitmq` is refused.

**Breaking changes:** `spec.subscriber.uri` is now `spec.subscriber.endpoint`, and `spec.deadLetter.uri` is now `spec.deadLetter.endpoint`: both accept an address as before. The `channels` of a gateway's ingestion policy are now its `feeds`, whose publisher is `feed:{name}`. The `credentials` query parameter of addresses, and the `CloudStreams:Transports:Credentials` configuration, are replaced by authentication policies and secrets. Subscriptions stored by a previous version must be updated, e.g. by renaming `uri` to `endpoint` and applying them again: until they are, their deliveries fail, and are retried, as they have no endpoint.

**Delivery:**
- **Encoding:** events are sent in the structured content mode of each transport's CloudEvents binding, as `application/cloudevents+json`, with the `cloudstreams-subscription` and `cloudstreams-offset` headers. Kafka messages are keyed by the event's `partitionkey`, or else its subject, so that events with the same key stay in order.
- **Confirmation:** a delivery succeeds once the transport has confirmed it.
  - Kafka producers wait for every in-sync replica, and are idempotent.
  - AMQP uses publisher confirms, and publishes persistent, mandatory messages, so that an event no queue receives fails rather than vanishing.
  - NATS with JetStream waits for JetStream's acknowledgement. Core NATS confirms nothing, and loses events no one listens to.
- **Failures:** a transport that cannot be reached, or that refuses an event, fails the delivery like an unreachable HTTP subscriber. So does a sink that does not exist, a secret that cannot be read, or a token that cannot be obtained, since an operator may fix them. Retry policies, circuit breakers and dead letters therefore apply unchanged.
- **Batches:** batches are sent as one message per event, except to another gateway, which receives them as `application/cloudevents-batch+json`.
- **Not supported:** deferred acknowledgements (`202 Accepted`) are HTTP only.

**Bridging gateways:** `cloudstreams://` delivers to another gateway's `POST /api/events/pub`, authenticated with an API key, a bearer token, or a token obtained with OAuth2 or OpenID Connect.
- **Loops:** the other gateway's split-horizon policy recognizes events that come back, so two instances can forward events to each other.
- **Refused events in a batch:** if the other gateway refuses one event of a batch, the whole batch is delivered again. Enable deduplication on the other gateway, so that the events it already stored are not stored twice.

**Consumption:** a gateway reconciles the feeds it consumes with its resource, and with the `Feed` resources it refers to, every few seconds. Credentials are read anew whenever the consumption of a feed starts.
- **Admission:** consumed events go through admission like published ones. The feed's name is their publisher, as `feed:{name}`, which `publisher` rate limits apply to.
- **Decoding:** messages may carry an event in either content mode, or a batch. Attribute headers use each binding's prefix: `ce_` with Kafka, `cloudEvents:` or `cloudEvents_` with AMQP, `ce-` with NATS.
- **Acknowledgement:** a message is acknowledged once its events have been stored, ignored or refused. A refused event is logged.
- **Retries:** a message whose event could not be stored for now is consumed again, with a growing delay, so that no event is lost. That happens when the event is rate limited, or when the event store is unavailable. Kafka retries the message in place, which keeps its partition in order. JetStream and AMQP redeliver it.
- **Shared consumption:** replicas of a gateway share a feed, as a Kafka consumer group, a NATS queue group or a durable JetStream consumer, or competing AMQP consumers.
- **Failed consumption:** a feed whose consumption fails, e.g. because its server is unreachable, is consumed again after a delay that grows up to a minute.

#### PostgreSQL feeds

Gateways turn what happens in a PostgreSQL database into cloud events, without Debezium nor a message broker, in either of two ways.

**Transactional outbox.** An application writes the cloud events it publishes to an outbox table, in the transaction of the changes they describe, so that both are committed, or neither. The gateway consumes the table:

```sql
CREATE TABLE cloudevents_outbox (id bigserial PRIMARY KEY, event jsonb NOT NULL);
-- optional: wakes the gateway as soon as rows are added, rather than at its next poll
CREATE FUNCTION cloudevents_outbox_notify() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN PERFORM pg_notify('cloudevents_outbox', ''); RETURN NULL; END $$;
CREATE TRIGGER cloudevents_outbox_notify AFTER INSERT ON cloudevents_outbox FOR EACH STATEMENT EXECUTE FUNCTION cloudevents_outbox_notify();
```

```yaml
kind: Feed
metadata:
  name: orders-outbox
spec:
  endpoint:
    uri: postgres://db.example.com/orders?outbox=cloudevents_outbox&notify=cloudevents_outbox
    authentication: { basic: { use: orders-db } }
```

- **Rows:** `event` holds a cloud event in the structured content mode, as `jsonb`, `json` or `text`, and `id` orders the rows. Other columns are ignored.
- **Order:** rows are consumed in the order of their `id`. Only one replica of the gateway consumes the outbox at a time, the one that holds its advisory lock: the others stand by, and one of them takes over within seconds when it stops.
- **Once stored:** a row is deleted once its cloud event has been stored, refused or ignored, or marked with `keep={column}`, which sets the column to the current time. A cloud event that cannot be stored for now is consumed again, from the same row, so that nothing is skipped.
- **Latency:** the outbox is polled every second, or every 5 seconds when `notify` names the channel a trigger notifies, which wakes the gateway as soon as rows are committed.
- **Duplicates:** a gateway that stops after storing a cloud event, and before deleting its row, consumes it again. Enable [deduplication](#ingestion) to store it only once.

**Change data capture.** The gateway captures the changes of the tables of a publication through logical replication, with PostgreSQL's built-in `pgoutput` plugin, and turns each insert, update or delete into a cloud event:

```sql
-- requires wal_level = logical
CREATE PUBLICATION orders FOR TABLE orders, order_lines;
ALTER TABLE orders REPLICA IDENTITY FULL;   -- optional: deletes and updates then carry the whole previous row, rather than its key
```

```yaml
uri: postgres://db.example.com/orders?publication=orders&slot=cloudstreams_orders&typeprefix=com.example.
```

```json
{
  "specversion": "1.0",
  "id": "0/1A2B3C4D/0",
  "source": "postgres://db.example.com/orders",
  "type": "com.example.public.orders.update",
  "subject": "42",
  "time": "2026-11-30T10:00:00.0000000+00:00",
  "pglsn": "0/1A2B3C4D", "pgxid": "1234", "pgtable": "public.orders", "pgoperation": "update",
  "data": { "operation": "update", "schema": "public", "table": "orders", "key": { "id": 42 }, "before": { "id": 42, "status": "placed" }, "after": { "id": 42, "status": "paid" } }
}
```

- **Events:** the type is `{typeprefix}{schema}.{table}.{insert|update|delete}`, the subject the row's primary key, comma-separated if it has several columns, and the time that of the transaction's commit. Booleans, numbers and JSON columns keep their type in `data`; other columns are strings. Unchanged TOAST values, which logical replication does not send, are left out. Truncations are logged and ignored.
- **Replication slot:** the slot is created if it does not exist, and the publication must. The slot only moves past a transaction once the cloud events of all its changes have been stored: a gateway that stops resumes where it left off, and the ids of the events, derived from the transaction's position, let [deduplication](#ingestion) drop those captured again.
- **One consumer:** a slot only accepts one connection, so one replica of the gateway captures the changes, and another takes over when it stops.
- **Monitoring:** the `cloud_streams_gateway_feed_replication_lag_bytes` gauge reports how much WAL the slot retains.
- **⚠️ Removing a feed:** PostgreSQL retains the WAL a slot has not consumed, forever, which can fill the database's disk. Drop the slot of a feed that is removed for good, with `SELECT pg_drop_replication_slot('cloudstreams_orders')`, and consider setting `max_slot_wal_keep_size`. Cloud Streams never drops slots itself, so that a feed that is merely stopped loses nothing.
- **Permissions:** the user needs the `REPLICATION` attribute, or the `rds_replication` role on Amazon RDS, and the `SELECT` privilege on the published tables.

#### Cloud transports

Subscriptions deliver to, and gateways consume from, the managed messaging services of AWS, Google Cloud and Azure.

**Identity.** An endpoint without `authentication` uses the ambient identity of the process, as each cloud's SDK resolves it. That's what's recommended on Kubernetes:

| Cloud | Ambient identity | Secrets |
|---|---|---|
| AWS | the default credentials of the AWS SDK: environment variables, EKS Pod Identity, IAM roles for service accounts (a web identity), or the instance's profile | `basic`: an access key id as `username`, and its secret access key as `password` |
| Google Cloud | the application default credentials, e.g. GKE's Workload Identity, or `GOOGLE_APPLICATION_CREDENTIALS` | `apiKey`: the JSON key of a service account |
| Azure | `DefaultAzureCredential`, e.g. AKS' Workload Identity, a managed identity, or environment variables | `apiKey`: a connection string, whose namespace must be the address'; or `oauth2` / `oidc`, e.g. the client credentials of an Entra ID application, with the scope `https://servicebus.azure.net/.default` |

The identity of a broker or a gateway is the one of its pods: on Kubernetes, annotate the service accounts the operator creates, `<name>-broker` and `<name>-gateway`, as your cloud requires, e.g. with `eks.amazonaws.com/role-arn`, or use a secret.

- **Shared identity:** every subscription and feed of a namespace that sets no `authentication` uses the same identity. Grant it only what they all may use, or give an endpoint credentials of its own, e.g. in a sink.
- **Never sent elsewhere:** the ambient identity is only sent to the cloud. An SQS or SNS address with an `endpoint`, e.g. LocalStack's, requires `basic` credentials. A Service Bus address whose host isn't a namespace of Azure, e.g. `*.servicebus.windows.net`, requires a connection string. Otherwise, whoever edits a subscription could send the identity, or a token issued for the cloud, to a host of their own. Such endpoints are refused when they're admitted.

**Amazon SQS and SNS.** `sqs://{region}/{account}/{queue}` and `sns://{region}/{account}/{topic}`:
- **Messages:** cloud events are sent as structured cloud events, in batches of up to 10, whose message attributes carry the headers of the delivery, e.g. `cloudstreams-subscription`.
- **FIFO:** to a queue or a topic whose name ends with `.fifo`, the message group is the value of the context attribute `group` names, by default the cloud event's `partitionkey` or `subject`. The deduplication id is the cloud event's id, so that a redelivery within SQS' deduplication interval of 5 minutes is dropped.
- **Consumption:** from SQS only, with long polling (`wait`, 20 seconds by default) and the queue's visibility timeout, or `visibility`. A message is deleted once its cloud event is stored. One that isn't is made visible again after a backoff, and, from a FIFO queue, so are the messages received after it, so that their order is kept. Configure a redrive policy on the queue to set messages aside after a number of receives.
- **SNS fan-out:** consume the SQS queues a topic notifies. Their messages are unwrapped, whether raw message delivery is on or off.
- **Endpoint:** `endpoint` targets another endpoint than AWS', e.g. LocalStack's: `sqs://us-east-1/000000000000/orders?endpoint=http://localstack:4566`.

**Google Cloud Pub/Sub.** `pubsub://{project}/topics/{topic}` to publish, and `pubsub://{project}/subscriptions/{subscription}` to consume:
- **Messages:** cloud events are published as structured cloud events, whose attributes carry the headers of the delivery. A delivery succeeds once Pub/Sub confirmed the publication.
- **Ordering:** with `ordering=true`, the ordering key of a message is the cloud event's `partitionkey` or `subject`, so that a subscription with message ordering enabled receives the cloud events of a key in order.
- **Consumption:** a message is acknowledged once its cloud event is stored, and negatively acknowledged otherwise, after a backoff, so that Pub/Sub redelivers it, following the subscription's retry policy and dead-letter topic.
- **Emulator:** `emulator=localhost:8085` targets a Pub/Sub emulator.

**Azure Service Bus.** `servicebus://{namespace}.servicebus.windows.net/{queue or topic}`, and `?subscription={subscription}` to consume a topic:
- **Messages:** cloud events are sent as structured cloud events, in batches as large as the entity allows, whose application properties carry the headers of the delivery. The message id is the cloud event's id, so that an entity with duplicate detection drops redeliveries.
- **Sessions:** with `sessions=true`, the session of a message is the cloud event's `partitionkey` or `subject`, which a session-enabled entity requires, and a session-enabled entity is consumed session by session, in order.
- **Consumption:** with peek-lock. A message is completed once its cloud event is stored, and abandoned otherwise, after a backoff, until its maximum delivery count dead-letters it.
- **Emulator:** the connection string of the Service Bus emulator, whose namespace is `localhost`, works as any other.

**Azure Event Hubs.** Event Hubs are Kafka topics, through the Kafka endpoint of their namespace, which every tier but Basic has:

```yaml
endpoint:
  uri: kafka://orders.servicebus.windows.net:9093/orders?tls=true    # the event hub 'orders'
  authentication:
    basic:
      use: orders-event-hubs      # username: $ConnectionString, password: the namespace's connection string
```

### Admission

Until a gateway has loaded its configuration, it answers `503 Service Unavailable` (with `Retry-After`), rather than admitting events its policies were not applied to.

- **Time-based authorization rules** (`temporary`, `timeOfDay`) are evaluated against the time at which the gateway receives the event, not against its publisher-supplied `time` attribute. A `timeOfDay` range whose end precedes its start spans midnight, e.g. from 22:00 to 06:00.
- **Attribute patterns** match the `source` as it was published. A source without a path, such as `https://orders.example.com`, used to be compared with a trailing slash, so a pattern anchored with `$` never matched it. This also applies to the attribute patterns of metadata extraction.
- **Regular expressions** used by authorization rules, ingestion configurations and subscription attribute filters are not anchored: `order.created` also matches `xorder_createdx`. Use `^order\.created$` to match the whole value. Every match times out after 250 ms, and a match that times out is treated as a mismatch.
- **Data schemas** referenced by events' `dataschema` attribute are fetched over HTTP(S) only, never from private, loopback or link-local addresses, and kept in a bounded cache. A schema that cannot be fetched or parsed causes the event to be rejected with `400 Bad Request`:

```yaml
SchemaRegistry:
  AllowedHosts: [ schemas.example.com, '*.example.org' ]   # any public host if empty
  AllowPrivateNetworks: false
  Timeout: '00:00:10'
  MaxSize: 1048576                                         # bytes
  CacheSize: 1000
```

### Schema registry

JSON schemas can be registered as `Schema` resources, at `/api/resources/v1/schemas`:

```yaml
apiVersion: cloud-streams.io/v1
kind: Schema
metadata:
  name: order-placed
spec:
  compatibility: backward       # backward (default), forward, full or none
  versions:
    - version: 1
      schema: { "type": "object", "properties": { "id": { "type": "string" } }, "required": [ "id" ] }
```

**Versions:**
- Versions can be added, but neither changed nor removed. Their numbers increase.
- Each new version must be compatible with the previous one:
  - **backward:** the new version accepts every document the previous one accepts, so consumers on the new version can read older data;
  - **forward:** the previous version accepts every document the new one accepts;
  - **full:** both.

  An incompatible version is refused with `400 Bad Request`, which explains why.

**What the compatibility check verifies:**
- **Understood keywords:** `type`, `enum`, `const`, `required`, `properties`, `additionalProperties`, `items`, and numeric, length, item and property count bounds.
- **Other constraints,** such as `pattern`, `format`, `$ref` or `oneOf`: these are only accepted if they're unchanged.
- **Annotations,** such as `title` or `description`, are ignored.
- **Open schemas:** as in Confluent's Schema Registry, a schema that doesn't set `additionalProperties: false` accepts any other property. So adding a constrained property to it isn't backward compatible: documents that already carried that property with another value would be refused.

```
GET  /api/resources/v1/schemas/{name}/versions/{version|latest}   # the JSON schema of a version
POST /api/resources/v1/schemas/{name}/compatibility               # checks a JSON schema against the latest version, without changing anything
```

A gateway validates the data of the events an ingestion configuration applies to against a registered schema. The binding uses its latest version, or a pinned one, and applies whatever the validation policy, unless it skips validation:

```yaml
spec:
  events:
    - source: ^https://orders\.example\.com$
      type: order.placed
      schema:
        name: order-placed
        version: 1              # defaults to the latest version
```

Events whose data is invalid are refused with `400 Bad Request`, which names the version they were checked against. Gateways read schemas again at most every 10 seconds, so new versions apply shortly after they're registered.

### AsyncAPI

The gateways and the subscriptions of a namespace are described by an [AsyncAPI 3.0](https://www.asyncapi.com/docs/reference/specification/v3.0.0) document, which tells what can be published, with the schemas of the data, and to whom it is delivered:

```
GET /api/resources/v1/namespaces/{namespace}/asyncapi              # JSON, or YAML with 'Accept: application/yaml' or '?format=yaml'
GET /api/resources/v1/namespaces/{namespace}/asyncapi?gateway=orders
```

It requires the reader role in the namespace. The dashboard downloads it from the *Gateways* page, `kubectl cloud-streams asyncapi` writes it, and the `GetAsyncApiDocument` MCP tool returns it.

**What it describes,** from the point of view of the applications that use Cloud Streams:
- **Servers:** one per gateway, at its public address, which is its ingress host, or the first hostname of its HTTP route. A gateway whose address is unknown, e.g. one Cloud Streams doesn't deploy, gets the placeholder host `gateway.example.com`. Its security schemes are those of its publishers: an API key in a header, a bearer token, or a Standard Webhooks signature, and a bearer token when the cluster's ingestion authentication is enabled.
- **Messages:** one per entry of the gateway's `spec.events`. Their payload is the cloud event, in the structured content mode, whose `source` and `type` are constants when the patterns match a single value, and regular expressions otherwise. Its `data` is described by the JSON schema the entry binds, the pinned version or the latest one. A schema that isn't registered is said to be missing.
- **`send` operations:** one per message, which publishers send to the gateway's `/api/events/pub`.
- **`receive` operations:** one per subscription, on a channel at its subscriber's address, or `sink:{name}`. They list every message of the namespace, which the subscription's partition and filter narrow down: these are described as they are by the `x-cloud-streams-partition` and `x-cloud-streams-filter` extensions, and the delivery mode, and whether deliveries are signed, by `x-cloud-streams-delivery`.

**Typed clients** can be generated from it with the [AsyncAPI CLI](https://www.asyncapi.com/tools/cli), e.g. models of the events' data:

```console
$ kubectl cloud-streams asyncapi -n tenant-a > asyncapi.yaml
$ asyncapi generate models typescript asyncapi.yaml -o ./models
$ asyncapi generate models csharp asyncapi.yaml -o ./Models --namespace Orders.Events
```

### Resource validation

Subscriptions, brokers and gateways are validated when they are created, replaced or patched, and rejected with `400 Bad Request` if their spec could only fail at runtime. The response names each invalid field, e.g. *"'spec.subscriber.rateLimit' must be greater than '0'"*. The checks cover:

- **Regular expressions** that don't compile: attribute filters (unless they are runtime expressions), authorization rules, and gateway event patterns.
- **CloudEvents SQL filters** that don't parse, call a function that doesn't exist, or can't evaluate to a boolean.
- **URIs:** webhook, acknowledgement callback and service URIs must be absolute HTTP(S) URIs. The endpoints of subscribers, dead-letter services, sinks and feeds may also be the address of another transport, without credentials in it, and their authentication must suit their transport (see [Transports](#transports)).
- **Retry policies:** a backoff is required, an exponential backoff needs a positive exponent, `maxAttempts` must be positive or `-1`, and `statusCodes` must be HTTP status codes.
- **Required fields:** a filter's expression, a mutation's expression or webhook, a partition's id, an attribute sequencing strategy's attribute name, a payload rule's maximum size, and the bounds of time-based rules (with `from` not after `to`).
- **Numbers:** positive rate limits and split-horizon chain lengths, and stream offsets of at least `-1`.

Status updates are never validated, so a broker can still record the state of a subscription that was stored before these checks existed.

`?dryRun=true` on `POST`, `PUT` and `PATCH` validates a resource without saving it, which is how the dashboard's forms check what they are about to save:
- **Validated:** `200 OK`.
- **Refused:** `400 Bad Request`, with the errors keyed by the path of each invalid field, e.g. `{ "errors": { "spec.subscriber.endpoint": [ "..." ] } }`.
- **Creating a resource that already exists:** `409 Conflict`.

A dry-run creation used to save the resource anyway.

`POST api/resources/v1/namespaces/{namespace}/gateways/{name}/test` evaluates a cloud event against a gateway spec that need not be saved, `{ "spec": { ... }, "event": { ... } }`, without storing or counting the event; rate limits and deduplication do not apply. It responds with the `outcome` (`accepted`, `ignored`, `rejected` or `invalid`), the `status` publishers would get, the `reason`, and for an accepted event the attributes it would be stored with and the metadata extracted from it. It requires the Administer policy, and the standalone API, which ingests no events, responds `501 Not Implemented`.

### Concurrent updates

Every update of a resource is atomic: it only applies to the state it was computed against, so concurrent writers, such as the broker, the acknowledgement endpoints and the dashboard, never overwrite each other.

- A patch that names an expected `resourceVersion` fails with `409 Conflict` if the resource has changed since then. Replacements always expect the version of the resource they carry.
- A patch that doesn't name one is applied again to the new state if the resource changes while it is being applied.
- A JSON patch that cannot be applied, for example because a `test` operation fails, fails with `409 Conflict` and changes nothing. It used to be reported as `304 Not Modified`.

The broker patches a subscription's status against the latest version it knows of. On a conflict, it reads the subscription again and applies its change to the current state.

### Partitions

`GET /api/core/v1/cloud-events/partitions/{type}` lists the ids of the partitions of a type (`by-source`, `by-type`, `by-subject`, `by-correlation-id`, `by-causation-id`), sorted case-insensitively, page by page (`maxResults`, up to 1000, and `continuationToken`), optionally filtered by a case-insensitive `prefix`. Partitions belong to a namespace: `namespace` selects it, `default` if omitted.

Partition ids are kept in an index in Redis, updated as events are ingested, so that listing and searching them never loads them all. Earlier versions listed them with KurrentDB projections, whose state grows with every partition until it reaches KurrentDB's maximum projection state size. On upgrade, the index is backfilled once from those projections, which are no longer used afterwards: the `cloud_events_partition_*` projections can then be stopped and deleted from KurrentDB.

### Retention

By default, events are kept forever. A retention policy makes them expire once they are older than a maximum age, or beyond a maximum count of the latest ones:

```yaml
Retention:                       # e.g. Retention__MaxAge=P30D
  MaxAge: P30D                   # an ISO 8601 duration
  MaxCount: 1000000
```

- **How it's applied.** Gateways apply the policy at startup, as KurrentDB's `$maxAge` and `$maxCount` metadata of the `cloud-events` stream, and KurrentDB enforces it.
  - The policy belongs to the stream, which every gateway shares: configure the same one on every gateway.
  - An application without a policy leaves the current one as it is. Setting both values to `0` removes it.
- **Expired events** can no longer be read, by subscriptions or otherwise, and are removed from disk when KurrentDB is scavenged. Until then, loosening the policy makes them readable again.
- **Partitions** skip the events that expired.
- **Offsets** don't change: the stream's metadata (`GET /api/core/v1/cloud-events/stream`) reports the policy and `firstOffset`, the offset of the first event retained. Partitions report their own `firstOffset`.
- **Subscriptions behind the retained range** never receive the events that expired. They resume with the first one retained:
  - the broker logs a warning with the offsets they missed;
  - the subscription health endpoint reports them as `expiredEvents`;
  - the dashboard warns on the subscription's page.

### Working with events

The dashboard's *Events* menu offers, besides the list and the timeline:

- **Live**: the cloud events the gateway ingests, as they arrive, optionally filtered by source and/or type. The gateway's hub (`api/ws/events`) filters them: a client calls `Subscribe(source, type)`, with either left empty to match any, and only receives the matching events. Up to 500 events are kept on the page, and pausing it counts what it misses. `/events/live?source=…&type=…` opens it filtered.
- **Search**: `GET /api/core/v1/cloud-events/search` reads the stream, or a partition (`partitionType` and `partitionId`), forwards from its start, from `from`, or from `offset`, and returns the records that match every criterion: `id`, `attributes[name]=regex` (for example `attributes[type]=order`), and `expression`, a jq condition on the record (for example `.data.total > 100`). Nothing is indexed: a search stops once it has found `maxResults` matches (20 by default, 100 at most), has read `maxScanned` records (10,000 at most), or has reached `to` or the end, and returns `nextOffset` to continue from, and the amount of records it `scanned`.
- **Trace**, i.e. *where's my event?*: `GET /api/core/v1/cloud-events/trace?id=…&source=…&namespace=…` finds a cloud event by its id, and its source if several use the same id, among the 10,000 most recent of its namespace (`maxScanned`, 100,000 at most). It tells how it was ingested: its offset, when it was recorded, the gateway that ingested it, its partitions, and the trace of its ingestion. For every subscription of the namespace, it tells what happened to the event, with a sentence that explains why:

  | Outcome | Meaning |
  |---|---|
  | `delivered` | the subscription is past the event, which it delivered, unless an operator skipped it |
  | `pending` | the subscription has yet to deliver it, behind `ahead` records, e.g. because it is suspended, or its subscriber unreachable |
  | `awaiting-ack` | the event has been delivered, and the subscriber deferred its acknowledgement |
  | `faulted` | the event faulted the subscription, which is stuck on it, with the `fault` |
  | `dead-lettered` | the event could not be delivered, and has been set aside, with its `deadLetter` |
  | `filtered-out` | the event doesn't match the subscription's filter, evaluated as its broker does |
  | `not-selected` | the event isn't in the partition the subscription consumes |
  | `not-subscribed` | the event was recorded before the subscription started, from the end of its stream |
  | `unknown` | the subscription doesn't track its offset, or the event isn't among the most recent of its partition |

  Nothing is recorded per delivery: outcomes are inferred from the state of the subscriptions, so a replayed subscription tells the state of its replay. An event that isn't found returns `404`, which tells why it may be missing, e.g. because the gateway refused it. The trace of the ingestion is linked to the tracing backend with `CloudStreams:Tracing:TraceUri`, the chart's `telemetry.traceUri`, in which `{traceId}` is replaced, e.g. `https://jaeger.example.com/trace/{traceId}`. The dashboard's *Trace* page, the MCP tool `TraceEvent`, `kubectl cloud-streams trace` and the aggregated API's `cloudevents/{id}/trace` serve it too.
- **Publish**: `POST /api/core/v1/cloud-events/publish` publishes a cloud event as the calling user, through the gateway's admission pipeline (validation, deduplication, rate limits and schema), and returns its `outcome` (`stored`, `duplicate` or `ignored`). It requires the operator role, and returns `501` on the standalone API, which has no gateway. The page starts from a blank event or from the latest event of a source and type.

The details of an event show its data as indented JSON, as text, or, for binary data (`data_base64`), as a hexadecimal preview, and can copy the event or its data, and download the data as a file of its media type.

`POST /api/resources/v1/namespaces/{namespace}/subscriptions/{name}/redeliver`, with `{ "offset": 42 }` (an offset in the stream) or `{ "partition": { "type": "by-source", "id": "…" }, "offset": 3 }`, delivers a recorded event to the subscriber of a subscription once more, mutated as the subscription mutates events, without going through its filter or moving its offset. It requires the operator role, returns the subscriber's status, or `502` if the subscriber refused it, and is offered by the details of an event in the list and in search results.

### Dashboard

- **Navigation.** The menu follows the flow of events: *Events*, then ingestion (*Gateways*, *Feeds*, *Schemas*), delivery (*Brokers*, *Sinks*, *Subscriptions*) and *Namespaces*. The **?** menu at the top right opens the help, and *About*.
- **Help.** `/help` explains each concept, with an example. The ⓘ button next to the title of a page summarizes its concept and links to its section, as does *Help about this page* in the **?** menu.
- **Subscriptions needing attention.** Red and yellow badges next to *Subscriptions* count the faulted and suspended subscriptions of every namespace the user may read, live. Their tooltip names the namespaces, and the subscriptions whose subscriber is unreachable but still being retried. Clicking them lists those subscriptions (`/subscriptions?status=attention`).
- **Resources.** The gateway, broker and subscription lists can be:
  - sorted by clicking their column headers;
  - filtered by name, or by labels with the same selectors as the API (`env=prod,tier!=db`, `tier in (edge,core)`).
- **Details.** Selecting a row, or pressing Enter on it, opens the resource's read-only details, from which administrators edit it.
- **Saving changes.** Before an edit is saved, the editor shows the changes it makes to the specification, labels and annotations, which are all it saves.
- **Forms.** Subscriptions, brokers, gateways, schemas, sinks and feeds are created and edited with guided forms, in a modal. Endpoints are edited with their authentication, whose secret values can be read from a secret.
  - **Steps:** the subscription form asks for the subscriber, the events (a partition, attribute patterns or a jq condition, with a preview on the latest events), a transformation, and where delivery starts and what happens to failures. The broker form asks for its health check, the subscriptions it handles, with a live count, and their delivery defaults. The gateway form asks for its health check, authorization rules, validation, ingestion limits, event configurations bound to registered schemas, and split-horizon policy. The schema form asks for the compatibility rule and a version, pasted, uploaded or generated from the data of the latest event of a type.
  - **Form or YAML:** the YAML tab shows the same resource, and edits in either show in the other. *Open in the advanced editor* carries what has been filled in to the editor.
  - **Validation:** each step is checked before the next. The server then validates the resource without saving it, and its errors are shown next to the fields they concern.
  - **Review:** before saving, the form summarizes the resource in plain language, and shows the changes an edit makes. For a broker, it lists the subscriptions whose effective settings change.
  - **Testing a gateway:** the gateway form evaluates an example event against the gateway as edited, before it is saved, and tells whether it would be stored, ignored as a loop, refused by authorization, or invalid, and why.
  - **Schema versions:** the schema form checks a new version against the latest one before saving it, and compares any two versions.
  - **Schemas page:** the dashboard lists the registered schemas, with their compatibility rule and latest version.
- **Export and import.**
  - Export downloads the selected resources as one YAML file, holding only what users own: name, labels, annotations and spec.
  - Import, for administrators, reads such a file, or JSON. Each resource is created, or updated if it exists, and the dashboard reports what became of each one.
- **Theme.** The dashboard follows the system's light or dark theme. The navigation bar can force either, and the browser remembers the choice.
- **Overview.** The home page shows:
  - the events recorded per hour over the last 24 hours;
  - subscriptions by status and subscriber state, and those needing attention;
  - the health of gateways, brokers, and the dependencies of the gateway serving the dashboard (Redis, KurrentDB, the projections and admission control);
  - the most active sources and types among the latest events.

  It refreshes every 30 seconds. The activity comes from `GET /api/core/v1/cloud-events/stream/activity?period=PT24H&buckets=24&sampleSize=500`, which counts the events of each slice of the period with a binary search on the stream's timestamps, so it costs a few dozen reads per slice whatever the stream's size.
- **Subscription details.** Selecting a subscription's name opens its page (`/subscriptions/{name}`):
  - its state, lag and pending acknowledgement;
  - its fault, if any, with the event that caused it, and buttons to retry or skip that event;
  - its lag and acknowledgement rate, charted from samples taken every 5 seconds while the page is open, since no history is kept;
  - its dead letters, which are its failure history, each of which can be redelivered;
  - a playground.
- **Playground.** On a subscription's page, or at `/playground` before creating one, a filter and a mutation can be tried against the latest events of the stream or of a partition, or against pasted sample events. It shows which events match and what the subscriber would receive. Nothing is saved or delivered, and mutation webhooks are not called. It uses `POST /api/resources/v1/subscriptions/test`, which only requires the reader role. Filter expressions apply to the record, as when the broker filters (for example `${ .metadata.contextAttributes.type == "order.placed" }`), and mutation expressions to the cloud event.
- **Partitions.** *Events > Partitions* lists the partitions of each type, searchable by prefix, page by page, with their size, first event and last activity, and links to their events. It uses `GET /api/core/v1/cloud-events/partitions/{type}/metadata`, which returns up to 100 partitions per page (25 by default). `/events?partitionType=BySource&partitionId=…` opens the event list on a partition.

### Monitoring

Gateways, brokers and the API expose two health endpoints, suited to liveness and readiness probes:

| Endpoint | Checks | Status |
|---|---|---|
| `/healthz/live` | none: the process is alive | always `200` |
| `/healthz` | Redis, KurrentDB, the projections Cloud Streams relies on and, on gateways, whether the admission configuration has been loaded | `503` if any check is unhealthy |

When the dashboard requires users to sign in, anonymous callers of `/healthz` only get the overall status, without the details of each check.

Gateways and brokers whose `spec.service.healthChecks` is set are probed at the configured interval, and their `status.healthStatus` updated. Every gateway replica, and the standalone API, monitors every gateway and broker, but only the process that holds the resource's lease in Redis probes it. The others take over when that process stops, or within twice the interval plus 10 seconds if it dies.

`GET /api/resources/v1/subscriptions/health` (optionally filtered with `labelSelector`) returns a root-level JSON array describing the health of each subscription, including its lag. It covers the namespaces the user may read; `GET /api/resources/v1/namespaces/{namespace}/subscriptions/health` covers one. It is designed to be consumed directly by monitoring tools such as Grafana. Official Grafana dashboards are available in [deployments/grafana](deployments/grafana).

Logs of the HTTP clients used by the OpenTelemetry exporters are lowered to `Warning` by default. Set `Logging__LogLevel__System.Net.Http.HttpClient.OtlpTraceExporter` (or `OtlpMetricExporter`/`OtlpLogExporter`) to restore them.

### API Reference

*Please refer to the [wiki](https://github.com/neuroglia-io/cloud-streams/wiki/API-Reference)📚.*

#### MCP

The gateway and the API serve a [Model Context Protocol](https://modelcontextprotocol.io) endpoint at `/mcp`, over the Streamable HTTP transport, so that agents can inspect and operate Cloud Streams. It requires the reader role, and the tools that change something require the operator role, as the endpoints they mirror do. The endpoint is stateless, so it needs no session affinity behind several replicas.

> **Upgrading:** earlier versions served the legacy SSE transport at `/mcp/sse`, which is no longer served, since it has no backpressure. Point agents at `/mcp`.

| Tool | Does | Role |
|---|---|---|
| `GetStreamMetadata`, `GetPartitionMetadata` | gets the metadata of the stream, or of a partition | reader |
| `ListPartitions` | lists the ids of the partitions of a type, page by page | reader |
| `ReadStream` | reads events from the stream, or from a partition | reader |
| `ListSubscriptions` | lists the subscriptions, with their phase, lag, subscriber state and fault | reader |
| `GetSubscription` | gets a subscription, with its spec and status | reader |
| `ListDeadLetters` | lists the events a subscription failed to deliver | reader |
| `SuspendSubscription`, `ResumeSubscription` | suspends or resumes a subscription | operator |
| `ReplaySubscription` | replays a subscription, from the start of the stream or from a point in time | operator |
| `SkipSubscriptionEvent` | skips the event that faulted a subscription | operator |
| `PublishEvent` | publishes an event, e.g. to test a subscription, through the gateway's admission pipeline. Gateways only | operator |

#### CloudEvents Subscriptions API

Cloud Streams implements the [CloudEvents Subscriptions API](https://github.com/cloudevents/spec/blob/main/subscriptions/spec.md) on top of its subscriptions, at `/api/cloudevents/v1/subscriptions`. The specification's HTTP binding is yet to be defined, so:

| Request | Does | Answers |
|---|---|---|
| `POST /api/cloudevents/v1/subscriptions` | creates a subscription, whose id the server assigns | `201 Created`, with its `Location` |
| `GET /api/cloudevents/v1/subscriptions` | lists the subscriptions, including those created otherwise | `200 OK` |
| `GET /api/cloudevents/v1/subscriptions/{id}` | gets a subscription | `200 OK`, or `404 Not Found` |
| `PUT /api/cloudevents/v1/subscriptions/{id}` | updates a subscription. It doesn't create missing ones | `200 OK`, or `404 Not Found` |
| `DELETE /api/cloudevents/v1/subscriptions/{id}` | deletes a subscription | `200 OK` with the deleted subscription, or `404 Not Found` |

Reading requires the reader role, and writing the admin role. Errors are problem details.

```json
{
  "source": "https://github.com/cloudevents",
  "filters": [
    { "any": [ { "exact": { "type": "com.github.push" } }, { "prefix": { "type": "com.github.pull_request" } } ] },
    { "not": { "suffix": { "subject": "/spec" } } }
  ],
  "sink": "https://subscriber.example.com/events",
  "protocol": "HTTP"
}
```

**How a subscription maps onto Cloud Streams:**
- **Sink:** the `sink` is the subscriber.
- **Filters:** `source`, `types` and `filters` are compiled into the subscription's filter:
  - `exact`, `prefix` and `suffix` expressions on different attributes become attribute filters;
  - anything that uses `all`, `any`, `not` or `sql` otherwise becomes a CloudEvents SQL filter, e.g. `(type = 'com.github.push') AND (NOT ((EXISTS subject AND subject LIKE '%/spec')))`;
  - matches are case-sensitive, and an event that doesn't define an attribute doesn't match it: matches on optional attributes are guarded by `EXISTS`, so that `not` keeps that meaning;
  - a filter that CloudEvents SQL can't address, on an attribute whose name isn't made of lower-case letters and digits, or with a value that contains a backslash, becomes a runtime expression, as before. It can't be combined with the `sql` dialect.
- **Offset:** the subscription tracks an offset, starting at the end of the stream, which `config.offset` can override.
- **Round trips:** the subscription as submitted is kept in the `cloudevents.io/subscription` annotation, and returned as is. Subscriptions created otherwise are described as well as they can be: a partition by source or type becomes `source` or `types`, attribute filters that are anchored literals become `exact`, `prefix` or `suffix` filters, and CloudEvents SQL filters become `sql` filters. Other filters are left out.

**Refused with `400 Bad Request`:**
- any `protocol` other than `HTTP`;
- `sinkcredential`;
- the `headers` protocol setting, and any `method` other than `POST`;
- configuration keys other than `offset`;
- a `sql` filter that isn't a valid CloudEvents SQL filter.

**Behavior change:** filters that use `all`, `any` or `not` used to become runtime expressions. Subscriptions stored by previous versions keep theirs, which still work as before; they become CloudEvents SQL filters when they're next submitted through the API.

## Contributing

👋 **Welcome Contributors!**

We're thrilled that you're interested in contributing to our project on GitHub. Whether you're a seasoned developer or new to open source, there are many ways you can contribute and make a difference.

### How to Contribute

1. **Fork the Repository**: Start by forking our repository to your GitHub account.
2. **Clone the Repository**: Clone the forked repository to your local machine using `git clone`.
3. **Create a Branch**: Create a new branch for your contribution (`git checkout -b my-feature`).
4. **Make Changes**: Make your changes and additions to the codebase.
5. **Commit Changes**: Commit your changes with descriptive commit messages.
6. **Push Changes**: Push your changes to your forked repository (`git push origin my-feature`).
7. **Submit a Pull Request**: Open a pull request from your forked repository to our main repository.

### Types of Contributions

- **Bug Fixes**: Help us squash those pesky bugs.
- **Feature Additions**: Introduce new features or enhancements.
- **Documentation**: Improve our documentation to make it more comprehensive.
- **Code Optimization**: Help optimize existing code for better performance.
- **Issue Reporting**: Report bugs, suggest features, or ask questions by opening issues.

### Code of Conduct

Please review and adhere to our [Code of Conduct](CODE_OF_CONDUCT.md) while participating in this project.

### Get in Touch

If you have any questions or need assistance, feel free to reach out via GitHub issues or discussions.

### Let's Build Together!

Every contribution counts, no matter how big or small. We appreciate your time and effort in making our project better. Thank you for being part of our open source community!

Happy Coding! 🚀

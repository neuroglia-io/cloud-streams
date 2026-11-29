# `kubectl cloud-streams`

A [kubectl plugin](https://kubernetes.io/docs/tasks/extend-kubectl/kubectl-plugins/) to operate Cloud Streams subscriptions and read cloud event streams: list subscriptions with their lag, describe them, suspend and resume them, skip the event a faulted subscription is stuck on, replay them, list and redeliver their dead letters, and read or follow the cloud event stream of a namespace.

It talks to the Kubernetes API server only, with your kubeconfig: whatever authenticates you to the cluster (client certificates, tokens, exec plugins such as cloud provider logins) authenticates the plugin, and Kubernetes RBAC decides what you may do.

## Requirements

- The `Subscription` custom resources (`subscriptions.cloud-streams.io`), which the Cloud Streams Helm chart installs. `get` and `describe` read them directly.
- The **Cloud Streams aggregated API** (`subresources.cloud-streams.io/v1`), served through the Kubernetes API server, which the chart installs when `api.aggregation.enabled` is `true`. Every other command goes through it, as does the `LAG` column of `get`. Without it, `get` and `describe` still work, showing `-` for the lag, and the other commands fail with:

  ```
  Error from server (NotFound): the Cloud Streams aggregated API (subresources.cloud-streams.io/v1) is not installed in this cluster: install the Cloud Streams chart with the value 'api.aggregation.enabled=true'
  ```

## Installation

### With krew

With [krew](https://krew.sigs.k8s.io/) installed, install the plugin from the manifest attached to a [release](https://github.com/neuroglia-io/cloud-streams/releases):

```shell
kubectl krew install --manifest-url=https://github.com/neuroglia-io/cloud-streams/releases/download/<tag>/cloud-streams.yaml
```

See [`deployments/krew`](../../../deployments/krew/README.md) for details.

### Manually

Download the archive of your platform from a [release](https://github.com/neuroglia-io/cloud-streams/releases) (`kubectl-cloud_streams_<linux|darwin|windows>_<amd64|arm64>`), check it against the release's `checksums.txt`, extract it, and put `kubectl-cloud_streams` (`kubectl-cloud_streams.exe` on Windows) anywhere on your `PATH`:

```shell
curl -LO https://github.com/neuroglia-io/cloud-streams/releases/download/<tag>/kubectl-cloud_streams_linux_amd64.tar.gz
tar -xzf kubectl-cloud_streams_linux_amd64.tar.gz kubectl-cloud_streams
sudo install kubectl-cloud_streams /usr/local/bin/
kubectl cloud-streams version
```

kubectl turns the `_` of the executable's name into a `-`, so the plugin runs as `kubectl cloud-streams`. The executable is self-contained: it does not need .NET to be installed.

### From source

```shell
dotnet publish src/cli/CloudStreams.Kubectl -c Release -r linux-x64 --self-contained -p:PublishSingleFile=true -o dist
```

## Global options

| Option | Description |
|---|---|
| `--kubeconfig <path>` | The kubeconfig file to use. Defaults to the files listed by `KUBECONFIG`, or to `~/.kube/config` |
| `--context <name>` | The kubeconfig context to use. Defaults to the current context |
| `-n, --namespace <namespace>` | The namespace to act on. Defaults to the namespace of the context, or `default` |

Commands that print something accept `-o, --output table|json|yaml`. Errors are printed on the standard error, kubectl-style (`Error from server (Conflict): ...`), and make the plugin exit with a non-zero code.

## Commands

### `get [subscriptions] [name]`

Lists subscriptions, or gets one, with their lag:

```shell
$ kubectl cloud-streams get -n tenant-a
NAME       PHASE    SUBSCRIBER    ACKED   LAG   FAULTED   AGE
orders     active   reachable     3       0               2m53s
payments   active   unreachable   42      7     42        5d

$ kubectl cloud-streams get -A                          # all namespaces, with a NAMESPACE column
$ kubectl cloud-streams get subscription orders -o yaml # the custom resource
```

- `ACKED` is the offset of the next event the subscription delivers; `FAULTED` the offset of the event it faulted on, if it is faulted.
- `LAG` comes from the `health` subresource of the aggregated API. If it cannot be read, `-` is shown and a single warning is printed on the standard error.
- `-o json|yaml` prints the custom resources, as a `List` when listing.

### `describe subscription <name>`

Shows the subscriber, the partition, filter, mutation and dead-letter settings, the phase, the state of the subscriber, the acked offset, the lag, the fault (title and detail) and the faulted offset, followed by the recent Kubernetes events of the subscription:

```shell
$ kubectl cloud-streams describe subscription orders -n tenant-a
Name:              orders
Namespace:         tenant-a
Created:           2026-11-29T14:14:22Z (5m8s ago)
Subscriber:        http://echo.tenant-a.svc/events
Partition:         <none>
Filter:            <none>
Mutation:          <none>
Dead Letters:      <none>
Suspended:         false
Phase:             active
Subscriber State:  reachable
Acked Offset:      3
Lag:               0 (of 3 events)
Fault:             <none>
Faulted Offset:    <none>
Events:
  Type     Reason      Age     From                      Message
  ----     ------      ----    ----                      -------
  Normal   Suspended   4m44s   cloud-streams.io/broker   The delivery of cloud events is suspended
  Normal   Resumed     4m44s   cloud-streams.io/broker   The delivery of cloud events has resumed
```

### `suspend <name>` and `resume <name>`

Suspending a subscription stops its delivery and keeps its offset; resuming it restarts the delivery where it stopped. Resuming a **faulted** subscription also clears its fault, so the event it faulted on is retried:

```shell
$ kubectl cloud-streams suspend orders
subscription.cloud-streams.io/orders suspended
$ kubectl cloud-streams resume orders
subscription.cloud-streams.io/orders resumed
```

### `skip <name> [--offset N]`

Skips the event a faulted subscription faulted on, and resumes its delivery from the next one. The offset defaults to the subscription's `status.stream.faultedOffset`; if the subscription is not faulted, the plugin says so and exits with 1. An explicit `--offset` must be the faulted offset, or the server refuses it (409 Conflict), so that you never skip an event you did not mean to:

```shell
$ kubectl cloud-streams skip payments
subscription.cloud-streams.io/payments skipped event 42
```

### `replay <name> [--from <date-time>] [--yes]`

Replays a subscription from the start of the stream, or from the first event recorded at or after an ISO 8601 date and time. Since this redelivers events to the subscriber, the plugin asks for confirmation, and refuses to proceed without `-y, --yes` when its input is not a terminal:

```shell
$ kubectl cloud-streams replay orders --from 2026-11-01T00:00:00Z --yes
subscription.cloud-streams.io/orders replayed from 2026-11-01T00:00:00Z
```

### `dead-letters <name> [--limit N] [--forwards] [--offset N]`

Lists the dead letters of a subscription: the events it failed to deliver and set aside. The most recent come first, unless `--forwards` is set; `--limit` defaults to 20:

```shell
$ kubectl cloud-streams dead-letters orders
OFFSET   EVENT OFFSET   TIME                   ID     TYPE                          SOURCE                       REASON
1        42             2026-11-29T11:00:05Z   e-42   com.example.order.placed.v1   https://orders.example.com   Delivery Failed: The subscriber responded with 500
```

`-o json|yaml` prints the dead letters, events included.

### `redeliver <name> (--dead-letter N | --offset N [--partition type:id])`

Redelivers, once, either a dead letter (by the `OFFSET` listed by `dead-letters`) or a recorded event (by its offset in the stream, or in the partition specified by `--partition`), and prints the outcome. If the subscriber refuses the event again (the server answers 502), the plugin says so and exits with 1:

```shell
$ kubectl cloud-streams redeliver orders --dead-letter 1
subscription.cloud-streams.io/orders redelivered dead letter 1
$ kubectl cloud-streams redeliver orders --offset 7 --partition by-source:https://orders.example.com
```

### `events [--partition type:id] [--from N] [--limit N] [--follow]`

Reads the cloud event stream of the namespace, or one of its partitions. Without `--from`, it prints the `--limit` (20) most recent events, oldest first; with `--from`, the events from that offset on. `-f, --follow` then keeps polling the stream every second for the events appended after the last one read, until interrupted with Ctrl+C. While following, `-o json` prints one record per line and `-o yaml` one document per record:

```shell
$ kubectl cloud-streams events -n tenant-a --limit 3
OFFSET   TIME                                ID      TYPE                      SOURCE                         SUBJECT
0        2026-11-29T14:14:25.4390345+00:00   e2e-1   io.cloud-streams.e2e.v1   https://e2e.cloud-streams.io
1        2026-11-29T14:14:26.1539901+00:00   e2e-2   io.cloud-streams.e2e.v1   https://e2e.cloud-streams.io
2        2026-11-29T14:14:26.5009155+00:00   e2e-3   io.cloud-streams.e2e.v1   https://e2e.cloud-streams.io
$ kubectl cloud-streams events --partition by-type:com.example.order.placed.v1 --follow -o json
```

### `trace <id> [--source <uri>] [--all]`

Tells where a cloud event is: how it was ingested (offset, time, gateway, partitions, and the trace of its ingestion, linked to the tracing backend if the chart's `telemetry.traceUri` is set), and what happened to it for every subscription of the namespace. Subscriptions the event doesn't concern, i.e. `not-selected`, `filtered-out` and `not-subscribed`, are only listed with `--all`:

```text
$ kubectl cloud-streams trace order-42 -n tenant-a
Event:      order-42 (com.example.order.placed.v1) from https://orders.example.com
Offset:     1287
Recorded:   2026-11-29T11:58:00.0000000+00:00 (2m ago)
Gateway:    orders.tenant-a
Trace:      4bf92f3577b34da6a3ce929d0e0e4736 https://jaeger.example.com/trace/4bf92f3577b34da6a3ce929d0e0e4736
Partitions: by-source:https://orders.example.com, by-type:com.example.order.placed.v1
Outcomes:   1 pending, 1 dead-lettered, 2 delivered, 3 not-selected

SUBSCRIPTION   OUTCOME         OFFSET   ACKED   AHEAD   DETAIL
shipping       pending         41       34      7       [suspended] The subscription has yet to deliver the cloud event, behind 7 record(s): the subscription is suspended
billing        dead-lettered   41       50              The cloud event could not be delivered, and has been dead-lettered: it can be redelivered (The subscriber responded with 'BadRequest')
audit          delivered       1287     1290            The subscription is past the cloud event, which it delivered, unless an operator skipped it
invoicing      delivered       12       13              The subscription is past the cloud event, which it delivered, unless an operator skipped it

3 subscription(s) not concerned by the event are hidden: use --all to list them.
```

Outcomes are inferred from the state of the subscriptions, nothing being recorded per delivery: `delivered` means that the subscription is past the event, which an operator may also have skipped, and a replayed subscription tells the state of its replay. The event is looked for among the 10,000 most recent of the namespace.

### `asyncapi [--gateway <name>] [-o yaml|json]`

Writes the AsyncAPI 3.0 document of the namespace, as YAML by default: the events its gateways admit, with the schemas of their data, and its subscriptions, with their filters. `--gateway` only describes one gateway:

```console
$ kubectl cloud-streams asyncapi -n tenant-a > asyncapi.yaml
$ asyncapi generate models typescript asyncapi.yaml -o ./models
```

### `version`

Prints the version of the plugin.

### Partitions

`--partition` takes a partition written `type:id`, split at the first `:` (so ids may contain colons, as URIs do), where the type is one of `by-source`, `by-type`, `by-subject`, `by-correlation-id` and `by-causation-id`. The `by-` prefix may be omitted: `source:https://orders.example.com`.

## RBAC

The plugin needs the following permissions in the namespaces it acts on. The chart's reader, operator and admin ClusterRoles grant them; bind them with a RoleBinding (or a ClusterRoleBinding, for `get -A`).

| Command | Verb | API group | Resources |
|---|---|---|---|
| `get`, `describe` | `get`, `list` | `cloud-streams.io` | `subscriptions` |
| `describe` | `list` | `""` (core) | `events` |
| `get` (lag), `describe` (lag) | `get` | `subresources.cloud-streams.io` | `subscriptions/health` |
| `dead-letters` | `get` | `subresources.cloud-streams.io` | `subscriptions/deadletters` |
| `events` | `get` | `subresources.cloud-streams.io` | `cloudevents` |
| `trace` | `get` | `subresources.cloud-streams.io` | `cloudevents/trace` |
| `asyncapi` | `get` | `subresources.cloud-streams.io` | `asyncapi` |
| `suspend`, `resume`, `skip`, `replay`, `redeliver` | `create` | `subresources.cloud-streams.io` | `subscriptions/suspend`, `subscriptions/resume`, `subscriptions/skip`, `subscriptions/replay`, `subscriptions/redeliver` |

For instance, a role allowed to read subscriptions and skip faulted events, but not to replay them:

```yaml
apiVersion: rbac.authorization.k8s.io/v1
kind: Role
metadata:
  name: cloud-streams-on-call
  namespace: tenant-a
rules:
- apiGroups: [cloud-streams.io]
  resources: [subscriptions]
  verbs: [get, list]
- apiGroups: [subresources.cloud-streams.io]
  resources: [subscriptions/health, subscriptions/deadletters, cloudevents]
  verbs: [get]
- apiGroups: [subresources.cloud-streams.io]
  resources: [subscriptions/suspend, subscriptions/resume, subscriptions/skip]
  verbs: [create]
```

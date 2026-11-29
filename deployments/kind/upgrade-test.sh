#!/usr/bin/env bash
# Upgrades Cloud Streams from a previous release to the chart and the images of the working tree, on a disposable cluster such as kind, and checks that
# nothing is lost on the way: the resources, the offsets of the subscriptions, and the delivery of the events published before and after the upgrade.
#
#   MODE=kubernetes  installs the previous release in Kubernetes mode, then upgrades it. The operator updates the CustomResourceDefinitions, which
#                    'helm upgrade' leaves as they are, and rolls the workloads out with the new images
#   MODE=redis       installs the previous release in Redis mode, then copies its resources into Kubernetes with the 'migrate' command of the new
#                    operator, as the README describes, and upgrades it to the Kubernetes mode
#
# Usage: CONTEXT=kind-cloud-streams PREVIOUS=0.89.0 MODE=kubernetes TAG=e2e deployments/kind/upgrade-test.sh
#   CONTEXT   the kubeconfig context of the cluster: every command names it, so that no other cluster is ever touched
#   PREVIOUS  the release to upgrade from, whose chart and images are published
#   TAG       the tag of the images of the working tree, which the cluster must already have
#   CLEANUP   'true' uninstalls everything the test installed once it's done, including the CustomResourceDefinitions
set -euo pipefail

: "${CONTEXT:?Set CONTEXT to the kubeconfig context of a disposable cluster}"
: "${PREVIOUS:?Set PREVIOUS to the release to upgrade from, e.g. 0.89.0}"
MODE=${MODE:-kubernetes}
TAG=${TAG:-e2e}
RELEASE=${RELEASE:-cs}
NAMESPACE=${NAMESPACE:-cloud-streams}
PORT=${PORT:-18090}
MANAGEMENT_PORT=${MANAGEMENT_PORT:-18091}
CLEANUP=${CLEANUP:-false}

root=$(cd "$(dirname "$0")/../.." && pwd)
chart="$root/deployments/helm/cloud-streams"
gateway="$RELEASE-cloud-streams-gateway"
broker="$RELEASE-cloud-streams-broker"
kinds="brokers feeds gateways schemas sinks subscriptions"

k() { kubectl --context "$CONTEXT" "$@"; }
h() { helm --kube-context "$CONTEXT" "$@"; }
step() { echo; echo "=== $*"; }
fail() { echo "FAILED: $*" >&2; exit 1; }
# a command that fails without saying why, e.g. in a pipeline, still tells where
trap 'echo "FAILED at line $LINENO: $BASH_COMMAND" >&2' ERR

# the version the operator stamps the CustomResourceDefinitions with, which CloudStreams.Core generates
version=$(sed -n 's|.*<VersionPrefix>\(.*\)</VersionPrefix>.*|\1|p' "$root/src/core/CloudStreams.Core/CloudStreams.Core.csproj")
[ -n "$version" ] || fail "the version of CloudStreams.Core couldn't be read"

cleanup() {
  [ "$CLEANUP" = "true" ] || return 0
  step "Cleaning up"
  h uninstall "$RELEASE" -n "$NAMESPACE" --wait > /dev/null 2>&1 || true
  k delete clusterrolebinding cloud-streams-upgrade-test --ignore-not-found > /dev/null
  k delete namespace "$NAMESPACE" --ignore-not-found --wait=true > /dev/null
  for kind in $kinds; do k delete crd "$kind.cloud-streams.io" --ignore-not-found > /dev/null; done
}
pf_pid=""
stop_port_forward() { [ -z "$pf_pid" ] || { kill "$pf_pid" 2> /dev/null || true; wait "$pf_pid" 2> /dev/null || true; pf_pid=""; }; }
dump() {
  echo; echo "=== State of the cluster"
  k get all,gateways,brokers,subscriptions -n "$NAMESPACE" || true
  for component in operator gateway broker api; do k logs -n "$NAMESPACE" -l app.kubernetes.io/component=$component --tail=100 --prefix 2> /dev/null || true; done
}
trap 'status=$?; stop_port_forward; [ $status -eq 0 ] || dump; cleanup; exit $status' EXIT

# forwards $PORT to port 80 of the specified service of the release's namespace, and $MANAGEMENT_PORT to the specified port of its management endpoint, if
# any, until the next call or the end of the test. The management API is reached at $api_port: the management port if one is forwarded, else $PORT
port_forward() {
  stop_port_forward
  local ports=("$PORT:80")
  api_port=$PORT
  if [ -n "${2:-}" ]; then ports+=("$MANAGEMENT_PORT:$2"); api_port=$MANAGEMENT_PORT; fi
  k port-forward -n "$NAMESPACE" "service/$1" "${ports[@]}" > /dev/null 2>&1 &
  pf_pid=$!
  timeout 90 bash -c "until curl -sf http://localhost:$PORT/healthz > /dev/null; do sleep 2; done" || fail "the service '$1' isn't healthy"
}

# publishes the events e2e-<from> to e2e-<to> to the gateway the port is forwarded to
publish() {
  for i in $(seq "$1" "$2"); do
    curl -sf -X POST "http://localhost:$PORT/api/events/pub" -H 'Content-Type: application/cloudevents+json' \
      -d "{\"specversion\":\"1.0\",\"id\":\"e2e-$i\",\"source\":\"https://e2e.cloud-streams.io\",\"type\":\"io.cloud-streams.e2e.v1\",\"data\":{\"index\":$i}}" \
      || fail "the event e2e-$i wasn't published"
  done
}

# waits until the specified command succeeds, for the specified amount of seconds at most
eventually() {
  local seconds=$1; shift
  local deadline=$((SECONDS + seconds))
  until "$@"; do
    [ $SECONDS -lt $deadline ] || return 1
    sleep 2
  done
}

# counts the events e2e-<from> to e2e-<to> the subscriber has received
delivered() { k logs -n "$NAMESPACE" deployment/echo | grep -oE 'e2e-[0-9]+' | sort -u | awk -F- -v from="$1" -v to="$2" '$2 >= from && $2 <= to' | wc -l; }
all_delivered() { [ "$(delivered "$1" "$2")" -ge $(($2 - $1 + 1)) ]; }
wait_for_deliveries() { eventually 180 all_delivered "$1" "$2" || fail "the subscriber didn't receive the events e2e-$1 to e2e-$2, but $(delivered "$1" "$2") of them"; }

# waits until the specified command prints the specified offset, acknowledged by the subscription
offset_is() { local expected=$1; shift; [ "$("$@" 2> /dev/null)" = "$expected" ]; }
wait_for_offset() { local expected=$1; shift; eventually 120 offset_is "$expected" "$@" || fail "the subscription's acknowledged offset isn't $expected, but '$("$@" 2> /dev/null || true)'"; }
kubernetes_offset() { k get subscription orders -n "$NAMESPACE" -o jsonpath='{.status.stream.ackedOffset}'; }
api_offset() { curl -sf "http://localhost:$api_port/api/resources/v1/namespaces/default/subscriptions/orders" | jq -r '.status.stream.ackedOffset // empty'; }

kubernetes_settings=(--set resources.store=kubernetes --set operator.replicaCount=1 --set api.replicaCount=1 --set operator.workloads.gateway.replicaCount=1 --set operator.workloads.broker.replicaCount=1)
redis_settings=(--set gateway.replicaCount=1 --set broker.replicaCount=1)
# releases before 0.90.0 named the KurrentDB settings 'eventstore': the previous chart's values tell which name it takes
if helm show values oci://ghcr.io/neuroglia-io/charts/cloud-streams --version "$PREVIOUS" 2> /dev/null | grep -q '^kurrentdb:'; then previous_store=kurrentdb; else previous_store=eventstore; fi
previous_connections=(--set "$previous_store.connectionString=kurrentdb://kurrentdb.$NAMESPACE.svc:2113?tls=false" --set redis.connectionString="redis.$NAMESPACE.svc:6379")
# releases since 0.92.0 serve the management API of the gateways the chart deploys on a port of their own, 'gateway.endpoints.management.port' (see #290)
if helm show values oci://ghcr.io/neuroglia-io/charts/cloud-streams --version "$PREVIOUS" 2> /dev/null | grep -q '^  endpoints:'; then previous_management_port=8081; else previous_management_port=""; fi
connections=(--set kurrentdb.connectionString="kurrentdb://kurrentdb.$NAMESPACE.svc:2113?tls=false" --set redis.connectionString="redis.$NAMESPACE.svc:6379")

step "Installing KurrentDB and Redis"
k create namespace "$NAMESPACE" --dry-run=client -o yaml | k apply -f - > /dev/null
k apply -n "$NAMESPACE" -f "$root/deployments/kind/dependencies.yaml" > /dev/null
k rollout status -n "$NAMESPACE" deployment/kurrentdb --timeout=5m
k rollout status -n "$NAMESPACE" deployment/redis --timeout=5m

step "Deploying the subscriber"
k create deployment echo -n "$NAMESPACE" --image=mendhak/http-https-echo:35 --port=8080 --dry-run=client -o yaml | k apply -f - > /dev/null
k expose deployment echo -n "$NAMESPACE" --port=80 --target-port=8080 --dry-run=client -o yaml | k apply -f - > /dev/null
k rollout status deployment/echo -n "$NAMESPACE" --timeout=3m

if [ "$MODE" = "kubernetes" ]; then

  step "Installing Cloud Streams $PREVIOUS in Kubernetes mode"
  h install "$RELEASE" oci://ghcr.io/neuroglia-io/charts/cloud-streams --version "$PREVIOUS" -n "$NAMESPACE" --wait --timeout 10m "${kubernetes_settings[@]}" "${previous_connections[@]}"
  for kind in gateway broker; do
    timeout 300 bash -c "until kubectl --context '$CONTEXT' get $kind $RELEASE-cloud-streams-$kind -n '$NAMESPACE' > /dev/null 2>&1; do sleep 2; done"
    k wait --for=condition=Ready "$kind/$RELEASE-cloud-streams-$kind" -n "$NAMESPACE" --timeout=5m
  done

  step "Subscribing and publishing with $PREVIOUS"
  k apply -f - > /dev/null <<EOF
apiVersion: cloud-streams.io/v1
kind: Subscription
metadata:
  name: orders
  namespace: $NAMESPACE
spec:
  subscriber:
    endpoint: http://echo.$NAMESPACE.svc/events
  stream:
    offset: 0
EOF
  port_forward "$gateway-gateway"
  publish 1 3
  wait_for_deliveries 1 3
  wait_for_offset 3 kubernetes_offset

else

  step "Installing Cloud Streams $PREVIOUS in Redis mode"
  h install "$RELEASE" oci://ghcr.io/neuroglia-io/charts/cloud-streams --version "$PREVIOUS" -n "$NAMESPACE" --wait --timeout 10m "${redis_settings[@]}" "${previous_connections[@]}"

  step "Subscribing and publishing with $PREVIOUS"
  port_forward "$gateway" "$previous_management_port"
  curl -sf -X POST "http://localhost:$api_port/api/resources/v1/namespaces/default/subscriptions" -H 'Content-Type: application/json' \
    -d "{\"metadata\":{\"name\":\"orders\"},\"spec\":{\"subscriber\":{\"endpoint\":\"http://echo.$NAMESPACE.svc/events\"},\"stream\":{\"offset\":0}}}" > /dev/null \
    || fail "the subscription wasn't created"
  publish 1 3
  wait_for_deliveries 1 3
  wait_for_offset 3 api_offset

  step "Copying the resources of Redis into Kubernetes"
  # the brokers are stopped, so that no offset moves during the copy, and the CustomResourceDefinitions of the new version installed first
  k scale deployment "$broker" -n "$NAMESPACE" --replicas=0
  k rollout status deployment "$broker" -n "$NAMESPACE" --timeout=2m
  # Helm installed them with server-side apply too: the new version takes their fields over
  k apply --server-side --force-conflicts -f "$chart/crds" > /dev/null
  # the copy runs in the cluster, with a service account allowed to create namespaces and resources, as a kubeconfig's user would be
  k create serviceaccount cloud-streams-upgrade-test -n "$NAMESPACE" --dry-run=client -o yaml | k apply -f - > /dev/null
  k create clusterrolebinding cloud-streams-upgrade-test --clusterrole=cluster-admin --serviceaccount="$NAMESPACE:cloud-streams-upgrade-test" --dry-run=client -o yaml | k apply -f - > /dev/null
  k apply -f - > /dev/null <<EOF
apiVersion: batch/v1
kind: Job
metadata:
  name: migrate
  namespace: $NAMESPACE
spec:
  backoffLimit: 0
  template:
    spec:
      serviceAccountName: cloud-streams-upgrade-test
      restartPolicy: Never
      containers:
        - name: migrate
          image: ghcr.io/neuroglia-io/cloud-streams-operator:$TAG
          imagePullPolicy: IfNotPresent
          args: [ migrate, --redis, redis.$NAMESPACE.svc:6379, --default-namespace, $NAMESPACE ]
EOF
  k wait --for=condition=Complete job/migrate -n "$NAMESPACE" --timeout=3m || { k logs -n "$NAMESPACE" job/migrate || true; fail "the copy failed"; }
  k logs -n "$NAMESPACE" job/migrate
  [ "$(kubernetes_offset)" = "3" ] || fail "the subscription was copied without its offset: '$(kubernetes_offset)'"

fi

step "Upgrading to the working tree, with the images '$TAG'"
stop_port_forward
h upgrade "$RELEASE" "$chart" -n "$NAMESPACE" --wait --timeout 10m --set image.tag="$TAG" "${kubernetes_settings[@]}" "${connections[@]}"
k rollout status deployment "$RELEASE-cloud-streams-operator" -n "$NAMESPACE" --timeout=5m

step "Checking that the operator updated the CustomResourceDefinitions to $version"
for kind in $kinds; do
  timeout 120 bash -c "until [ \"\$(kubectl --context '$CONTEXT' get crd $kind.cloud-streams.io -o jsonpath='{.metadata.annotations.cloud-streams\.io/version}')\" = '$version' ]; do sleep 2; done" \
    || fail "the CustomResourceDefinition '$kind.cloud-streams.io' wasn't updated to $version"
done

step "Checking that the workloads run the new images"
for kind in gateway broker; do
  name="$RELEASE-cloud-streams-$kind"
  timeout 300 bash -c "until kubectl --context '$CONTEXT' get $kind $name -n '$NAMESPACE' > /dev/null 2>&1; do sleep 2; done"
  timeout 300 bash -c "until kubectl --context '$CONTEXT' get deployment $name-$kind -n '$NAMESPACE' -o jsonpath='{.spec.template.spec.containers[0].image}' 2> /dev/null | grep -q ':$TAG\$'; do sleep 2; done" \
    || fail "the $kind's workload doesn't run the image '$TAG'"
  k rollout status deployment "$name-$kind" -n "$NAMESPACE" --timeout=5m
  k wait --for=condition=Ready "$kind/$name" -n "$NAMESPACE" --timeout=5m
done

step "Checking that the subscription resumes from its offset"
k get subscription orders -n "$NAMESPACE" > /dev/null || fail "the subscription was lost"
port_forward "$gateway-gateway"
publish 4 6
wait_for_deliveries 4 6
wait_for_offset 6 kubernetes_offset
k get gateways,brokers,subscriptions -n "$NAMESPACE"

step "Upgraded from $PREVIOUS ($MODE mode) to $version"

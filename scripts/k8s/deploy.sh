#!/usr/bin/env bash
set -euo pipefail
if [[ ${1:-} == --help ]]; then
    cat <<'USAGE'
Deploy to an existing namespace. Set KUBE_CONTEXT, INTASK_NAMESPACE, IMAGE_PREFIX,
IMAGE_TAG and FRONTEND_ORIGIN. Provide namespace Secrets before running:
  intask-migration-db: PGHOST, PGDATABASE, PGUSER, PGPASSWORD, TASK_DB_ROLE, WORKER_DB_ROLE
  intask-task-db: ConnectionStrings__InTask
  intask-worker: ConnectionStrings__InTask, ConnectionStrings__RabbitMQ
  intask-history: ConnectionStrings__History, ConnectionStrings__RabbitMQ
  intask-history-migration-db: PGHOST, PGDATABASE, PGUSER, PGPASSWORD, HISTORY_DB_ROLE
Provision the history database and its runtime role before deployment.
The migration account owns the task schema and provisions the Hangfire schema
for the existing worker role. PostgreSQL TLS options can be passed as PG* variables.
For HTTPS ingress set INGRESS_HOST, INGRESS_CLASS and TLS_SECRET. For private
images set REGISTRY_PULL_SECRET to the name of an existing registry Secret.
USAGE
    exit 0
fi
cd "$(dirname "$0")/../.."
: "${KUBE_CONTEXT:?}" "${INTASK_NAMESPACE:?}" "${IMAGE_PREFIX:?}" "${IMAGE_TAG:?}" "${FRONTEND_ORIGIN:?}"

k=(kubectl --context "$KUBE_CONTEXT" --namespace "$INTASK_NAMESPACE")
tmp=$(mktemp -d)
trap 'rm -rf "$tmp"' EXIT

render() {
    local component
    cp -R "deploy/k8s/$1" "$tmp/resources"
    cat > "$tmp/kustomization.yaml" <<YAML
apiVersion: kustomize.config.k8s.io/v1beta1
kind: Kustomization
namespace: $INTASK_NAMESPACE
resources:
  - resources
images:
YAML
    for component in api-gateway grpc-tasks worker history migrate; do
        printf '  - name: intask/%s\n    newName: %s/%s\n    newTag: "%s"\n' \
            "$component" "$IMAGE_PREFIX" "$component" "$IMAGE_TAG" >> "$tmp/kustomization.yaml"
    done
    if [[ $1 == base ]]; then
        printf '%s' "$FRONTEND_ORIGIN" > "$tmp/frontend-origin"
        cat >> "$tmp/kustomization.yaml" <<'YAML'
configMapGenerator:
  - name: intask-config
    files: [frontend-origin]
YAML
    fi
    if [[ -n ${REGISTRY_PULL_SECRET:-} ]]; then
        local kind=Deployment
        [[ $1 != migrations ]] || kind=Job
        cat >> "$tmp/kustomization.yaml" <<YAML
patches:
  - target:
      kind: $kind
    patch: |-
      - op: add
        path: /spec/template/spec/imagePullSecrets
        value: [{name: "$REGISTRY_PULL_SECRET"}]
YAML
    fi
    kubectl kustomize "$tmp"
    rm -r "$tmp/resources"
}

if [[ -n ${INGRESS_HOST:-} ]]; then
    : "${INGRESS_CLASS:?}" "${TLS_SECRET:?}"
    "${k[@]}" create ingress intask --class="$INGRESS_CLASS" \
        --rule="$INGRESS_HOST/*=api-gateway:8080,tls=$TLS_SECRET" --dry-run=client -o yaml > "$tmp/ingress.yaml"
    "${k[@]}" apply --dry-run=server -f "$tmp/ingress.yaml" >/dev/null
fi

# Each rollout gets its own Job. A completed Job from an older release cannot unlock it.
render migrations > "$tmp/job.yaml"
job=$("${k[@]}" create --dry-run=client -f "$tmp/job.yaml" -o json |
    jq 'del(.metadata.name) | .metadata.generateName = "intask-migrate-"' |
    "${k[@]}" create -f - -o name)

for ((i=0; i<100; i++)); do
    state=$("${k[@]}" get "$job" -o json | jq -r '.status.conditions[]? | select(.status == "True") | .type')
    if grep -qx Complete <<<"$state"; then break; fi
    if grep -qx Failed <<<"$state" || ((i == 99)); then
        "${k[@]}" logs "$job" --all-containers >&2 || true
        exit 1
    fi
    sleep 2
done

render base > "$tmp/hosts.yaml"
"${k[@]}" apply -f "$tmp/hosts.yaml"
for host in grpc-tasks api-gateway worker history; do
    "${k[@]}" rollout status "deployment/$host" --timeout=4m
done

if [[ -f "$tmp/ingress.yaml" ]]; then
    "${k[@]}" apply -f "$tmp/ingress.yaml"
else
    "${k[@]}" delete ingress intask --ignore-not-found
fi

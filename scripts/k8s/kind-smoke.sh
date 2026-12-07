#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/../.."
export IMAGE_PREFIX=${1:?prefix of prebuilt images required} IMAGE_TAG=${2:?tag required}
keep=${3:-}
tmp=$(mktemp -d)
export KUBECONFIG="$tmp/kubeconfig" INTASK_NAMESPACE=intask
cluster="intask-${RANDOM}-$$"
export KUBE_CONTEXT="kind-$cluster" FRONTEND_ORIGIN=http://localhost:5173
k=(kubectl --context "$KUBE_CONTEXT" -n "$INTASK_NAMESPACE")
cleanup() {
    local status=$?
    if ((status != 0)); then
        "${k[@]}" get pods,jobs,deployments >&2 || true
        "${k[@]}" get events --sort-by=.lastTimestamp | tail -25 >&2 || true
    fi
    if [[ $keep == --keep ]]; then
        printf 'Cluster: %s\nKubeconfig: %s\n' "$cluster" "$KUBECONFIG"
    else
        kind delete cluster --name "$cluster"
        rm -rf "$tmp"
    fi
}
trap cleanup EXIT

kind create cluster --name "$cluster" --kubeconfig "$KUBECONFIG" --wait 180s \
    --image "${KIND_NODE_IMAGE:-kindest/node:v1.36.1@sha256:3489c7674813ba5d8b1a9977baea8a6e553784dab7b84759d1014dbd78f7ebd5}"
images=()
for host in api-gateway grpc-tasks worker history migrate; do images+=("$IMAGE_PREFIX/$host:$IMAGE_TAG"); done
for image in postgres:18-alpine rabbitmq:4-management-alpine; do
    docker image inspect "$image" >/dev/null 2>&1 || docker pull "$image"
    images+=("$image")
done
# Export only the node architecture; the local Docker store may hold partial multi-platform indexes.
docker image save --platform "linux/$(docker version --format '{{.Server.Arch}}')" -o "$tmp/images.tar" "${images[@]}"
kind load image-archive --name "$cluster" "$tmp/images.tar"
rm "$tmp/images.tar"
kubectl create namespace "$INTASK_NAMESPACE"
kubectl label namespace "$INTASK_NAMESPACE" intask-smoke=true

# Use separate runtime credentials for the application and history database.
migration_password=$(openssl rand -hex 24)
task_password=$(openssl rand -hex 24)
worker_password=$(openssl rand -hex 24)
history_password=$(openssl rand -hex 24)
broker_password=$(openssl rand -hex 24)
secret() { "${k[@]}" create secret generic "$1" --from-env-file=/dev/stdin; }
secret intask-local-postgres <<ENV
POSTGRES_DB=intask
POSTGRES_USER=intask
POSTGRES_PASSWORD=$migration_password
ENV
secret intask-local-rabbitmq <<ENV
RABBITMQ_DEFAULT_USER=intask
RABBITMQ_DEFAULT_PASS=$broker_password
ENV
secret intask-task-db <<ENV
ConnectionStrings__InTask=Host=postgres;Database=intask;Username=intask_tasks;Password=$task_password
ENV
secret intask-worker <<ENV
ConnectionStrings__InTask=Host=postgres;Database=intask;Username=intask_worker;Password=$worker_password
ConnectionStrings__RabbitMQ=amqp://intask:$broker_password@rabbitmq:5672/
ENV
secret intask-history <<ENV
ConnectionStrings__History=Host=postgres;Database=intask_history;Username=intask_history;Password=$history_password
ConnectionStrings__RabbitMQ=amqp://intask:$broker_password@rabbitmq:5672/
ENV
secret intask-history-migration-db <<ENV
PGHOST=postgres
PGDATABASE=intask_history
PGUSER=intask
PGPASSWORD=$migration_password
HISTORY_DB_ROLE=intask_history
ENV
secret intask-migration-db <<ENV
PGHOST=postgres
PGDATABASE=intask
PGUSER=intask
PGPASSWORD=$migration_password
TASK_DB_ROLE=intask_tasks
WORKER_DB_ROLE=intask_worker
ENV
"${k[@]}" apply -k deploy/k8s/local
for service in postgres rabbitmq; do
    "${k[@]}" rollout status "statefulset/$service" --timeout=4m
done
"${k[@]}" exec -i postgres-0 -- psql -X -v ON_ERROR_STOP=1 -U intask -d intask <<SQL
CREATE ROLE intask_tasks LOGIN PASSWORD '$task_password';
CREATE ROLE intask_worker LOGIN PASSWORD '$worker_password';
CREATE ROLE intask_history LOGIN PASSWORD '$history_password';
CREATE DATABASE intask_history;
SQL

# Reject the rollout if the migration job fails, even on a clean namespace.
"${k[@]}" patch secret intask-migration-db --type merge -p '{"stringData":{"PGDATABASE":"intask_missing"}}'
if scripts/k8s/deploy.sh; then
    echo "Deployment unexpectedly succeeded with an invalid migration database" >&2
    exit 1
fi
failed=$("${k[@]}" get jobs -o json | jq '[.items[].status.conditions[]? | select(.type=="Failed" and .status=="True")] | length')
[[ $failed -ge 1 && -z $("${k[@]}" get deployments -o name) ]]
"${k[@]}" patch secret intask-migration-db --type merge -p '{"stringData":{"PGDATABASE":"intask"}}'
scripts/k8s/deploy.sh
scripts/k8s/check-cluster.py

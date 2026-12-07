#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/../.."
prefix=${1:?image prefix required}
tag=${2:?image tag required}

build() {
    docker build --label "org.opencontainers.image.revision=$(git rev-parse HEAD)" \
        --label "org.opencontainers.image.source=https://github.com/joaomarcelgomes/in-task" \
        -f "$2/Dockerfile" -t "$prefix/$1:$tag" .
}

build api-gateway src/Hosts/InTask.Host.ApiGateway
build grpc-tasks src/Hosts/InTask.Host.Grpc.Tasks
build worker src/Hosts/InTask.Host.Worker
build history src/Hosts/InTask.Host.History
build migrate src/InTask.Infra/Persistence

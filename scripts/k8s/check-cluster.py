#!/usr/bin/env python3
"""Exercise the disposable backend deployed by kind-smoke.sh."""

import base64
from contextlib import contextmanager
import json
import os
from pathlib import Path
import re
import subprocess
import time
from urllib.error import HTTPError
from urllib.request import Request, urlopen
from uuid import UUID, uuid4

context = os.environ["KUBE_CONTEXT"]
namespace = os.environ["INTASK_NAMESPACE"]
kubectl = ["kubectl", "--context", context, "-n", namespace]


def kube(*args, input_text=None):
    return subprocess.run([*kubectl, *args], input=input_text, capture_output=True,
                          text=True, check=True, timeout=255).stdout.strip()


def wait_for(description, predicate, timeout=240):
    end = time.monotonic() + timeout
    while time.monotonic() < end:
        if predicate():
            return
        time.sleep(2)
    raise RuntimeError(f"Timed out waiting for {description}")


@contextmanager
def forward(resource, port):
    process = subprocess.Popen([*kubectl, "port-forward", resource, f":{port}", "--address=127.0.0.1"],
                               stdout=subprocess.PIPE, text=True)
    try:
        line = process.stdout.readline()
        match = re.search(r"127\.0\.0\.1:(\d+) ->", line)
        if not match:
            raise RuntimeError(f"Could not forward {resource}: {line}")
        yield f"http://127.0.0.1:{match[1]}"
    finally:
        process.terminate()
        process.wait(timeout=10)


def http(base, method, path, body=None, headers=None):
    request = Request(base + path, method=method, data=json.dumps(body).encode() if body is not None else None,
                      headers={"Content-Type": "application/json", **(headers or {})})
    try:
        with urlopen(request, timeout=10) as response:
            return response.status, response.read()
    except HTTPError as error:
        return error.code, error.read()


def expect(base, method, path, status, body=None, headers=None):
    actual, payload = http(base, method, path, body, headers)
    if actual != status:
        raise RuntimeError(f"{method} {path}: expected {status}, got {actual}: {payload[:200]!r}")
    return payload


def sql(query):
    return kube("exec", "-i", "postgres-0", "--", "psql", "-XAtq", "-v", "ON_ERROR_STOP=1", "-U", "intask", input_text=query)


def create(gateway):
    key = uuid4()
    title = f"k8s-{key}"
    expect(gateway, "POST", "/api/tasks", 202, {"title": title, "description": "kind smoke"}, {"Idempotency-Key": str(key)})
    listing = kube("exec", "postgres-0", "--", "wget", "-qO-", "-T", "10",
                   "http://api-gateway:8080/api/tasks")
    tasks = json.loads(listing)["items"]
    task, = [item for item in tasks if item["title"] == title]
    task_id = UUID(task["id"])
    event_id = UUID(sql(f"""SELECT "Id" FROM "OutboxMessages" WHERE "TaskId"='{task_id}'"""))
    return task_id, event_id


def consume(task_id, event_id):
    password = json.loads(kube("get", "secret", "intask-local-rabbitmq", "-o", "json"))["data"]["RABBITMQ_DEFAULT_PASS"]
    auth = base64.b64encode(b"intask:" + base64.b64decode(password)).decode()
    with forward("pod/rabbitmq-0", 15672) as management:
        def delivered():
            status, body = http(management, "POST", "/api/queues/%2F/intask.task-created.v2/get",
                                {"count": 20, "ackmode": "ack_requeue_false", "encoding": "auto", "truncate": 10000},
                                {"Authorization": f"Basic {auth}"})
            if status == 404:
                return False
            if status != 200:
                raise RuntimeError(f"RabbitMQ queue read returned {status}")
            return any(m["properties"]["message_id"] == str(event_id) and json.loads(m["payload"])["id"] == str(task_id)
                       for m in json.loads(body))
        wait_for("matching TaskCreated.v2 in RabbitMQ", delivered)


def scale_dependency(name, replicas):
    kube("scale", f"statefulset/{name}", f"--replicas={replicas}")
    if replicas:
        kube("rollout", "status", f"statefulset/{name}", "--timeout=3m")
    else:
        kube("wait", "--for=delete", f"pod/{name}-0", "--timeout=2m")


def main():
    if not context.startswith("kind-intask-") or kube("get", "namespace", namespace, "-o", "jsonpath={.metadata.labels.intask-smoke}") != "true":
        raise RuntimeError("The smoke test requires a dedicated kind-smoke namespace.")
    with forward("deployment/api-gateway", 8080) as gateway:
        expect(gateway, "GET", "/health/ready", 200)
        task_id, event_id = create(gateway)
        path = f"/api/tasks/{task_id}"
        updated = json.loads(expect(gateway, "PUT", path, 200, {"title": "Edited", "description": "Checked", "status": "completed"}))
        assert updated["id"] == str(task_id) and updated["status"] == "completed"
        expect(gateway, "DELETE", path, 204)
        expect(gateway, "DELETE", path, 404)
        assert all(t["id"] != str(task_id) for t in json.loads(expect(gateway, "GET", "/api/tasks", 200))["items"])
        consume(task_id, event_id)
        print("CRUD and initial event delivery passed", flush=True)

        scale_dependency("rabbitmq", 0)
        try:
            expect(gateway, "GET", "/health/ready", 200)
            task_id, event_id = create(gateway)
            kube("rollout", "restart", "deployment/worker")
            kube("rollout", "status", "deployment/worker", "--timeout=4m")
        finally:
            scale_dependency("rabbitmq", 1)
        consume(task_id, event_id)
        print("Broker outage and worker rollout recovered with the original event ID", flush=True)

        scale_dependency("postgres", 0)
        try:
            expect(gateway, "GET", "/health/live", 200)
            expect(gateway, "GET", "/health/ready", 503)
        finally:
            scale_dependency("postgres", 1)
        wait_for("gateway readiness after restoring PostgreSQL", lambda: http(gateway, "GET", "/health/ready")[0] == 200)
        tasks = json.loads(expect(gateway, "GET", "/api/tasks", 200))["items"]
        assert any(item["id"] == str(task_id) for item in tasks)
        expect(gateway, "DELETE", f"/api/tasks/{task_id}", 204)
        kube("rollout", "restart", "deployment/grpc-tasks")
        kube("rollout", "status", "deployment/grpc-tasks", "--timeout=4m")
        wait_for("gateway after Task Service rollout", lambda: http(gateway, "GET", "/health/ready")[0] == 200)
        signals = sql(Path("deploy/k8s/worker-status.sql").read_text()).split("|")
        assert len(signals) == 3 and all(0 <= float(age) < 120 for age in signals[:2]) and float(signals[2]) >= 0
        print("Database recovery, Task Service rollout and worker health signals passed", flush=True)


if __name__ == "__main__":
    main()

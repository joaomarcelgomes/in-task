#!/usr/bin/env python3
"""Send one test task and verify its telemetry through Grafana's provisioned datasources."""
import base64
import json
import os
import time
from urllib.error import HTTPError
from urllib.parse import urlencode
from urllib.request import Request, urlopen
from uuid import uuid4

gateway = os.getenv("GATEWAY_URL", "http://127.0.0.1:5080").rstrip("/")
grafana = os.getenv("GRAFANA_URL", "http://127.0.0.1:3000").rstrip("/")
user = os.getenv("GRAFANA_USER", "admin")
password = os.environ["GRAFANA_ADMIN_PASSWORD"]
auth = "Basic " + base64.b64encode(f"{user}:{password}".encode()).decode()
trace = uuid4().hex
queue = "intask.task-created.v2"
services = {"intask-" + s for s in ("api-gateway", "grpc-tasks", "worker", "history")}


def request(url, headers=None, **kwargs):
    with urlopen(Request(url, headers=headers or {}, **kwargs), timeout=10) as response:
        data = response.read()
        return json.loads(data) if data else None


def api(path):
    return request(grafana + "/api/" + path, {"Authorization": auth, "Accept": "application/json"})


def proxy(source, path, **params):
    return api(f"datasources/proxy/uid/{source}/{path}?" + urlencode(params))


def trace_complete():
    try:
        result = proxy("tempo", f"api/traces/{trace}")
    except HTTPError as error:
        if error.code == 404:
            return False
        raise
    spans = {}
    insert_queries = set()
    for batch in result.get("batches", []):
        service = next(a["value"]["stringValue"] for a in batch["resource"]["attributes"] if a["key"] == "service.name")
        for scope in batch["scopeSpans"]:
            for span in scope["spans"]:
                tags = {tag["key"]: tag["value"] for tag in span.get("attributes", [])}
                if "db.npgsql.data_source" in tags:
                    raise AssertionError("Connection details found in exported trace")
                if "db.query.text" in tags:
                    sql = tags["db.query.text"]["stringValue"].strip()
                    if not sql.startswith("INSERT ") or f"telemetry-check-{trace}" in sql:
                        raise AssertionError("Expected a parameterized INSERT statement")
                    insert_queries.add(sql)
                spans[span["spanId"]] = (service, span)
    for table in ['"TaskItems"', '"OutboxMessages"', 'task_created_history']:
        if not any(query.startswith(f"INSERT INTO {table} ") for query in insert_queries):
            return False
    for service, span in spans.values():
        if service != "intask-history" or span["kind"] != "SPAN_KIND_CLIENT":
            continue
        chain = []
        while span:
            chain.append((service, span["name"], span["kind"]))
            service, span = spans.get(span.get("parentSpanId"), (None, None))
        if ({s for s, _, _ in chain} == services
                and ("intask-history", f"process {queue}", "SPAN_KIND_CONSUMER") in chain
                and ("intask-worker", f"send {queue}", "SPAN_KIND_PRODUCER") in chain
                and any(name == "task.create and enqueue" for _, name, _ in chain)):
            return True
    return False


def metrics_complete():
    def query(expr):
        return proxy("prometheus", "api/v1/query", query=expr)["data"]["result"]
    for expr in ["last_over_time(intask_service_ready[75s]) == 1",
                 "dotnet_process_memory_working_set_bytes", "dotnet_process_cpu_time_seconds_total"]:
        if not services.issubset(s["metric"]["job"] for s in query(expr)):
            return False
    return (query(f'rabbitmq_detailed_queue_consumers{{queue="{queue}"}} > 0')
            and query('intask_history_deliveries_total{outcome="stored"} > 0'))


def wait_for(description, check):
    end = time.monotonic() + 240
    while time.monotonic() < end:
        if check():
            print(description, flush=True)
            return
        time.sleep(3)
    raise RuntimeError(f"Timed out waiting for {description}, trace {trace}")


def main():
    for dashboard in ["intask-services", "intask-delivery"]:
        assert api("dashboards/uid/" + dashboard)["dashboard"]["panels"]
    title = f"telemetry-check-{trace}"
    request(gateway + "/api/tasks", {"Content-Type": "application/json", "Idempotency-Key": str(uuid4()),
            "traceparent": f"00-{trace}-{uuid4().hex[:16]}-01"}, method="POST",
            data=json.dumps({"title": title, "description": "Observability smoke test"}).encode())
    try:
        wait_for(f"Connected gateway-to-database trace {trace}", trace_complete)
        wait_for("Correlated history log", lambda: proxy("loki", "loki/api/v1/query_range",
                 query=f'{{service_name="intask-history"}} | trace_id = "{trace}" |= "Acknowledged"')["data"]["result"])
        wait_for("Service, queue and runtime metrics", metrics_complete)
    finally:
        for item in request(gateway + "/api/tasks")["items"]:
            if item["title"] == title:
                request(gateway + "/api/tasks/" + item["id"], method="DELETE")


if __name__ == "__main__":
    main()

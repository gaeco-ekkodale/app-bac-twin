# Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
#
# This file is part of the gaeco platform system.
#
# Use of this file is governed by the terms of the license
# in LICENSE.md at the root of this repository.
# Unauthorized copying, modification, distribution, or use of this file,
# via any medium, is strictly prohibited except as expressly permitted
# under that license.

"""End-to-end check of BACtwin against the local-e2e stack (PBI 9835).

Run: python -I tools/e2e_local.py   (stdlib only; docker for the Kafka console tools)

Works in the use case GAECO_USE_CASE (name, default Demo) among those assigned to BACtwin, which every
call names with the header X-Use-Case, and in its building named in testdata/bactwin-samples.json.
Walks the whole path with testdata/bactwin-samples.json: building tree and parent chain, Orts-BAS
proposal, every check of UC-6 2.10, create / save again / edit / change of the BAS, confirmation in
the graph (InstanceService), removal of the link when the building object is deleted (synthetic
IfcSensor), no event for another node, gaeco-mcp and the PluginHost. Prints one line per check and
exits non-zero if any check fails. Leaves the valid sample data points in the graph (demo data).
"""
import datetime
import json
import os
import subprocess
import sys
import time
import urllib.error
import urllib.parse
import urllib.request
import uuid

BACTWIN = os.environ.get("BACTWIN_URL", "http://localhost:5670")
INSTANCE = "http://localhost:5024"
KEYCLOAK = "http://localhost:9345/realms/gaeco/protocol/openid-connect/token"
GAECO_MCP = "http://localhost:5029/mcp"
PLUGINHOST = "http://localhost:5240"
USE_CASE_NAME = os.environ.get("GAECO_USE_CASE", "Demo")
USE_CASE = None  # the id of USE_CASE_NAME, from BACtwin's assigned use cases
BROKER = os.environ.get("GAECO_BROKER_CONTAINER", "gaeco-gaeco-broker-1")
CHANGES = "ekkodale.gaeco.graph.public.changes"
HERE = os.path.dirname(os.path.abspath(__file__))
SAMPLES = os.path.join(HERE, "..", "testdata", "bactwin-samples.json")

MONT = "https://gaeco.ekkodale.com/ontology/mont#"
DATA_POINT = MONT + "BACtwinDataPoint"
IFC = "https://identifier.buildingsmart.org/uri/buildingsmart/ifc/4.3/class/"
CONTAINS = "https://gaeco.ekkodale.com/ontology/containsElement"

failures = []


def check(name, ok, detail=""):
    print(f"[{'OK ' if ok else 'FAIL'}] {name}" + (f" - {detail}" if detail else ""), flush=True)
    if not ok:
        failures.append(name)
    return ok


def token():
    data = urllib.parse.urlencode({"client_id": "app-mcp", "client_secret": "change-me", "grant_type": "password",
                                   "username": "admin", "password": "admin", "scope": "openid"}).encode()
    with urllib.request.urlopen(KEYCLOAK, data) as r:
        return json.load(r)["access_token"]


TOKEN = token()


def http(method, url, body=None):
    # Content-Type only with a body: FastEndpoints answers 400 to a JSON GET without one.
    h = {"Authorization": f"Bearer {TOKEN}", **({"Content-Type": "application/json"} if body is not None else {})}
    if USE_CASE and url.startswith(BACTWIN):
        h["X-Use-Case"] = USE_CASE
    data = json.dumps(body).encode() if body is not None else None
    req = urllib.request.Request(url, data, h, method=method)
    try:
        with urllib.request.urlopen(req, timeout=60) as r:
            raw = r.read()
            return r.status, json.loads(raw) if raw else None
    except urllib.error.HTTPError as e:
        text = e.read().decode(errors="replace")
        try:
            return e.code, json.loads(text)
        except ValueError:
            return e.code, text[:300]


def wait_for(predicate, timeout=30, step=1.0):
    end = time.time() + timeout
    while time.time() < end:
        value = predicate()
        if value:
            return value
        time.sleep(step)
    return None


def kafka(tool, *args, stdin=None):
    cmd = ["docker", "exec", "-i", BROKER, f"/opt/kafka/bin/{tool}", "--bootstrap-server", "localhost:9092", *args]
    return subprocess.run(cmd, input=stdin, capture_output=True, text=True, encoding="utf-8",
                          env={**os.environ, "MSYS_NO_PATHCONV": "1"})


def end_offsets(topic):
    out = kafka("kafka-get-offsets.sh", "--topic", topic).stdout
    return {int(p): int(o) for _, p, o in (line.rsplit(":", 2) for line in out.split() if line)}


def read_from(topic, offsets):
    records = []
    for partition, offset in offsets.items():
        out = kafka("kafka-console-consumer.sh", "--topic", topic, "--partition", str(partition),
                    "--offset", str(offset), "--timeout-ms", "8000",
                    "--property", "print.headers=true", "--property", "print.key=true",
                    "--property", "key.separator=|KEY|").stdout
        for line in out.splitlines():
            parts = line.split("|KEY|")
            if len(parts) == 3:
                records.append(tuple(parts))
    return records


def produce(events, source="BACtwin-e2e"):
    """Graph events as another producer would send them (headers of the importers)."""
    lines = []
    for event_type, key, payload in events:
        headers = {
            "specVersion": "2.0", "eventType": event_type, "eventId": str(uuid.uuid4()),
            "occurredOn": datetime.datetime.now(datetime.timezone.utc).isoformat(),
            "useCase": USE_CASE, "sourceSystem": source, "actor": "e2e",
        }
        value = json.dumps(payload, separators=(",", ":"), ensure_ascii=False)
        lines.append(",".join(f"{k}:{v}" for k, v in headers.items()) + "\t" + key + "\t" + value)
    result = kafka("kafka-console-producer.sh", "--topic", CHANGES, "--property", "parse.headers=true",
                   "--property", "parse.key=true", stdin="\n".join(lines) + "\n")
    if result.returncode != 0:
        raise SystemExit(result.stderr)


class Mcp:
    """One MCP session over streamable HTTP (the use case chosen in gaeco-mcp lives in the session)."""

    def __init__(self, url):
        self.url, self.session, self.next_id = url, None, 0
        self._rpc("initialize", {"protocolVersion": "2025-03-26", "capabilities": {},
                                 "clientInfo": {"name": "bactwin-e2e", "version": "1"}})
        self._rpc("notifications/initialized", notify=True)

    def _rpc(self, method, params=None, notify=False):
        msg = {"jsonrpc": "2.0", "method": method, **({"params": params} if params is not None else {})}
        if not notify:
            self.next_id += 1
            msg["id"] = self.next_id
        h = {"Content-Type": "application/json", "Accept": "application/json, text/event-stream",
             "Authorization": f"Bearer {TOKEN}"}
        if self.session:
            h["Mcp-Session-Id"] = self.session
        with urllib.request.urlopen(urllib.request.Request(self.url, json.dumps(msg).encode(), h), timeout=60) as r:
            self.session = r.headers.get("Mcp-Session-Id") or self.session
            raw = r.read().decode("utf-8")
        if notify:
            return None
        if raw.lstrip().startswith("{"):
            return json.loads(raw)
        for line in raw.splitlines():
            if line.startswith("data:"):
                m = json.loads(line[5:])
                if m.get("id") == msg["id"]:
                    return m

    def call(self, tool, args=None):
        res = self._rpc("tools/call", {"name": tool, "arguments": args or {}})["result"]
        return "".join(c.get("text", "") for c in res.get("content", [])), res.get("isError", False)


def context(target_id):
    return http("GET", f"{BACTWIN}/api/targets/{target_id}/datapoints")


def data_point_ids(target_id):
    status, ctx = context(target_id)
    return {d["nodeId"] for d in ctx["dataPoints"]} if status == 200 else set()


def remove_all(target_id):
    status, ctx = context(target_id)
    for d in (ctx or {}).get("dataPoints", []) if status == 200 else []:
        http("DELETE", f"{BACTWIN}/api/targets/{target_id}/datapoints/{d['nodeId']}")
    wait_for(lambda: not data_point_ids(target_id), 30)


def save(target_id, data, edited=None):
    return http("POST", f"{BACTWIN}/api/targets/{target_id}/datapoints", {"input": data, "editedNodeId": edited})


def validate(target_id, data, edited=None):
    return http("POST", f"{BACTWIN}/api/targets/{target_id}/datapoints/check", {"input": data, "editedNodeId": edited})


def instance(node_id):
    return http("GET", f"{INSTANCE}/{USE_CASE}/Instances/{node_id}")


samples = json.load(open(SAMPLES, encoding="utf-8"))


def assigned_use_case():
    status, view = http("GET", f"{BACTWIN}/api/usecases")
    if status != 200 or not view.get("listed"):
        return None
    return next((u["id"] for u in view["useCases"] if u.get("name") == USE_CASE_NAME), "")


USE_CASE = wait_for(assigned_use_case, 60)
if not check(f"use case {USE_CASE_NAME} assigned to BACtwin", bool(USE_CASE)):
    sys.exit(1)
start_offsets = end_offsets(CHANGES)

# 1. Service, projection, catalog
status, st = http("GET", f"{BACTWIN}/api/status")
check("BACtwin server status", status == 200 and st["nodes"] > 0, json.dumps(st)[:200])
status, catalog = http("GET", f"{BACTWIN}/api/catalog")
lists = {l["key"]: l for l in (catalog or {}).get("lists", [])}
check("catalog with AMEV selection lists", status == 200 and len(lists.get("bactwinFunktion", {}).get("items", [])) == 188,
      catalog.get("version") if status == 200 else str(catalog))

# 2. Building, tree, targets (PBI 9828)
status, buildings = http("GET", f"{BACTWIN}/api/buildings")
building = next((b for b in buildings or [] if b["name"] == samples["building"]), None)
check("building list contains the HQ with building code", building is not None and building["buildingCode"] == "1",
      json.dumps(building)[:160])
status, tree = http("GET", f"{BACTWIN}/api/buildings/{building['id']}/tree")
check("tree has the IFC building, storeys, spaces", status == 200 and tree["ifcBuildings"] and tree["storeys"],
      f"{len(tree['storeys'])} storeys")


def resolve(target):
    storey = next(s for s in tree["storeys"] if s["name"] == target["storey"])
    if "space" in target:
        return next(sp for sp in storey["spaces"] if sp["name"] == target["space"])["id"]
    elements = storey["elements"] + [e for sp in storey["spaces"] for e in sp["elements"]]
    return next(e for e in elements if e["classification"] == target["elementClass"])["id"]


targets = [resolve(v["target"]) for v in samples["valid"]]
room = targets[0]

# 3. Parent chain and Orts-BAS proposal (PBI 9830)
status, ctx = context(room)
loc = ctx["location"] if status == 200 else {}
check("parent chain portfolio -> building -> storey -> space",
      status == 200 and loc.get("portfolioName") == "ekkodale" and loc.get("buildingCode") == "1"
      and (loc.get("storey") or {}).get("name") == "Ebene 0" and (loc.get("space") or {}).get("name") == "1",
      json.dumps({k: (v.get("name") if isinstance(v, dict) else v) for k, v in loc.items()})[:220])
check("Orts-BAS proposal from the graph", status == 200 and [s["value"] for s in ctx["ortsSuggestions"]] == ["1", "000001", "R0001"],
      json.dumps(ctx.get("ortsSuggestions") if status == 200 else ctx, ensure_ascii=False)[:200])

for t in set(targets):
    remove_all(t)

# 4. Create the valid samples (PBI 9832)
created = []
for sample, target in zip(samples["valid"], targets):
    status, result = validate(target, sample["input"])
    errors = [i for i in result["issues"] if i["severity"] == "Error"] if status == 200 else result
    warnings = sorted({i["field"] for i in result["issues"] if i["severity"] == "Warning"}) if status == 200 else []
    check(f"check passes: {sample['name']}", status == 200 and not errors and warnings == sorted(sample.get("expectWarnings", [])),
          f"{result['bas']['bas']} warnings={warnings}" if status == 200 else str(result))
    status, saved = save(target, sample["input"])
    ok = status == 200 and saved["status"] == "created"
    check(f"save creates the data point: {sample['name']}", ok, json.dumps(saved, ensure_ascii=False)[:200])
    if ok:
        created.append((target, saved))

for target, saved in created:
    confirmed = wait_for(lambda: saved["nodeId"] in data_point_ids(target), 30)
    check(f"confirmed by the graph (state topic): {saved['bas']}", bool(confirmed))
    status, node = instance(saved["nodeId"])
    props = {p.get("id") or p.get("identifier"): p.get("value") for ps in (node or {}).get("propertySets", []) for p in ps.get("properties", [])} \
        if status == 200 and isinstance(node, dict) else {}
    check("InstanceService has the node, named by its BAS", status == 200 and saved["bas"] in json.dumps(node, ensure_ascii=False),
          f"HTTP {status}")
    query = urllib.parse.quote(f"MATCH (a)-[r]->(e) WHERE a.id = '{saved['nodeId']}' RETURN a, r, e")
    status, graph = http("GET", f"{INSTANCE}/{USE_CASE}/Instances/filteredGraph?query={query}")
    check("mont:isAbout edge to the building object", status == 200 and target in json.dumps(graph) and "isAbout" in json.dumps(graph),
          f"HTTP {status}")

# 5. Saving again creates no duplicate and sends nothing
target, first = created[0]
status, again = save(target, samples["valid"][0]["input"], first["nodeId"])
check("saving the same data point again: unchanged, no event", status == 200 and again["status"] == "unchanged" and again["eventCount"] == 0,
      json.dumps(again)[:160])
status, dup = save(target, samples["valid"][0]["input"])
check("creating the same BAS a second time is rejected", status == 422, f"HTTP {status}")

# 6. Every check of UC-6 2.10 (PBI 9831)
for case in samples["invalid"]:
    # A fresh address, so only the check under test fires (the BAS of valid[0] exists already).
    base = dict(samples["valid"][0]["input"], objectInstance=900, funktionNr=8) if "afterSave" not in case else dict(samples["valid"][0]["input"])
    base.update(case["patch"])
    status, result = validate(room, base)
    severity = case.get("severity", "Error")
    hit = status == 200 and any(i["field"] == case["field"] and i["code"] == case["code"] and i["severity"] == severity
                                for i in result["issues"])
    check(f"check '{case['check']}' -> {severity} at {case['field']}", hit,
          "; ".join(f"{i['field']}:{i['code']}" for i in result["issues"]) if status == 200 else str(result))
    if severity == "Error":
        status, _ = save(room, base)
        check(f"  save blocked ({case['check']})", status == 422, f"HTTP {status}")

# 7. Edit: one value, then the BAS
edited_input = dict(samples["valid"][0]["input"], description="Raumtemperatur Raum 1 (geändert)")
status, upd = save(target, edited_input, first["nodeId"])
check("edit a value: updated, one event", status == 200 and upd["status"] == "updated" and upd["eventCount"] == 1, json.dumps(upd)[:160])
renamed_input = dict(edited_input, funktionNr=2)
status, rep = save(target, renamed_input, first["nodeId"])
check("change the BAS: replaced (new node, old removed)", status == 200 and rep["status"] == "replaced" and rep["previousNodeId"] == first["nodeId"],
      json.dumps(rep)[:200])
gone = wait_for(lambda: rep["nodeId"] in data_point_ids(target) and first["nodeId"] not in data_point_ids(target), 30)
check("graph shows only the new node", bool(gone))
check("old node deleted in InstanceService", wait_for(lambda: instance(first["nodeId"])[0] == 404, 20) is not None)
status, back = save(target, samples["valid"][0]["input"], rep["nodeId"])   # restore the demo data point
wait_for(lambda: back["nodeId"] in data_point_ids(target), 30) if status == 200 else None

# 8. Building object deleted -> link removed (PBI 9833), with a synthetic sensor
storey = next(s for s in tree["storeys"] if s["name"] == "Ebene 0")
sensor = str(uuid.uuid4())
produce([
    ("node.upserted", sensor, {"id": sensor, "classificationIdentifier": IFC + "IfcSensor",
                               "properties": {IFC.replace("/class/", "/prop/") + "Name": "E2E Temperaturfühler",
                                              IFC.replace("/class/", "/prop/") + "GlobalId": "e2e" + sensor[:19]}}),
    ("relation.upserted", storey["id"], {"subject": {"id": storey["id"], "classificationIdentifier": IFC + "IfcBuildingStorey"},
                                         "propertyUri": CONTAINS, "object": {"id": sensor, "classificationIdentifier": IFC + "IfcSensor"}}),
])
seen = wait_for(lambda: context(sensor)[0] == 200, 30)
check("synthetic IfcSensor arrives in the projection", bool(seen))
sensor_input = dict(samples["valid"][0]["input"], ortsBlocks=["1", "00SEN1", "R0001"], objectInstance=50, description="E2E Sensor")
status, sp = save(sensor, sensor_input)
check("data point at the sensor", status == 200 and sp["status"] == "created", json.dumps(sp)[:160])
wait_for(lambda: sp["nodeId"] in data_point_ids(sensor), 30)
others_before = data_point_ids(room)
produce([("node.deleted", sensor, {"id": sensor})])
removed = wait_for(lambda: instance(sp["nodeId"])[0] == 404, 40)
check("sensor deleted -> its data point removed from the graph", removed is not None)
check("data points of other objects untouched", data_point_ids(room) == others_before, f"{len(others_before)} at room 1")

# 9. No event of BACtwin writes another node (BR-06), nothing in the DLQ
records = read_from(CHANGES, start_offsets)
own = [(h, k, v) for h, k, v in records if "sourceSystem:BACtwin," in h + "," and "sourceSystem:BACtwin-e2e" not in h]
foreign = []
for h, k, v in own:
    body = json.loads(v)
    if "node.upserted" in h and body.get("classificationIdentifier") != DATA_POINT:
        foreign.append(k)
    if "relation" in h and (body["subject"]["id"] if isinstance(body["subject"], dict) else body["subject"]) != k:
        foreign.append(k)
check("every BACtwin node event is a data point node", len(own) > 0 and not foreign, f"{len(own)} events, foreign={foreign[:3]}")
status, dlq = http("GET", f"{BACTWIN}/api/dead-letters")
check("no rejected BACtwin event (DLQ)", status == 200 and not dlq, json.dumps(dlq)[:200])

# 10. gaeco-mcp (PBI 9834)
try:
    gm = Mcp(GAECO_MCP)
    gm.call("list_use_cases", {"useCase": USE_CASE})
    schema, err = gm.call("describe_schema", {})
    view = next((c["view"] for c in json.loads(schema)["classifications"] if c["classification"] == DATA_POINT), None)
    check("gaeco-mcp schema has the BACtwin data point view", view is not None, view or schema[:200])
    if view:
        rows, err = gm.call("query_properties", {"sql": f"SELECT id, bactwin_bas, bacnet_object_type, bacnet_device_instance, bacnet_object_instance FROM {view}"})
        check("gaeco-mcp returns BAS and BACnet address", not err and back["nodeId"] in rows, rows[:200])
        # The relation view is named after the edge; its subject column after the first domain class
        # gaeco-mcp met (aasresource_id), also for BACtwin data points.
        sql = (f"SELECT d.id, d.bactwin_bas FROM r_is_about r JOIN {view} d ON d.id = r.aasresource_id "
               f"WHERE r.object_id = '{room}'")
        rows, err = gm.call("query_properties", {"sql": sql})
        check("gaeco-mcp lists the data points of room 1", not err and back["nodeId"] in rows, rows[:200])
        # mcp_ancestors follows the containment upwards; a data point hangs at its place by an outgoing
        # isAbout edge, so it is located through the place it is about.
        sql = (f"SELECT a.name, a.classification, a.depth FROM r_is_about r, mcp_ancestors(r.object_id) a "
               f"WHERE r.aasresource_id = '{back['nodeId']}'")
        rows, err = gm.call("query_properties", {"sql": sql})
        check("gaeco-mcp locates a data point (mcp_ancestors)", not err and "Ebene 0" in rows, rows[:200])
except Exception as e:  # noqa: BLE001 - report and go on
    check("gaeco-mcp reachable", False, repr(e)[:200])

# 11. App registered in the PluginHost (PBI 9827)
status, plugins = http("GET", f"{PLUGINHOST}/api/plugins/my-plugins")
ids = [p["id"] for p in plugins or []] if status == 200 else []
check("PluginHost lists app-bac-twin", "app-bac-twin" in ids, ", ".join(ids))

print(f"\n{len(failures)} failed" + (": " + ", ".join(failures) if failures else ""))
sys.exit(1 if failures else 0)

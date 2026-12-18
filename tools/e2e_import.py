# Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
#
# This file is part of the gaeco platform system.
#
# Use of this file is governed by the terms of the license
# in LICENSE.md at the root of this repository.
# Unauthorized copying, modification, distribution, or use of this file,
# via any medium, is strictly prohibited except as expressly permitted
# under that license.

"""End-to-end check of the mass import against a local gaeco stack.

Run: python -I tools/e2e_import.py <AKS list .xlsx> [--keep]   (stdlib only)

Preview, import into the demo building (BACTWIN_BUILDING, default Medical Clinic), confirmation in the graph, the same import again
(nothing changes), taking the import back (its data points disappear, the sample data points stay).
--keep leaves the imported data points in the graph (demo data) and skips taking it back.
"""
import json
import os
import sys
import time
import urllib.error
import urllib.parse
import urllib.request
import uuid

BACTWIN = os.environ.get("BACTWIN_URL", "http://localhost:5670")
KEYCLOAK = "http://localhost:9345/realms/gaeco/protocol/openid-connect/token"
BUILDING = os.environ.get("BACTWIN_BUILDING", "Medical Clinic")
DEVICE = 1100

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


def http(method, url, body=None, content_type=None):
    h = {"Authorization": f"Bearer {TOKEN}", **({"Content-Type": content_type} if content_type else {})}
    req = urllib.request.Request(url, body, h, method=method)
    try:
        with urllib.request.urlopen(req, timeout=300) as r:
            raw = r.read()
            return r.status, json.loads(raw) if raw else None
    except urllib.error.HTTPError as e:
        text = e.read().decode(errors="replace")
        try:
            return e.code, json.loads(text)
        except ValueError:
            return e.code, text[:300]


def run_import(building_id, path, apply, place_map=None):
    boundary = uuid.uuid4().hex
    fields = {"deviceInstance": str(DEVICE), "instanceStart": "1", "sourceFromFile": "true",
              "placeMap": json.dumps(place_map or {}), "apply": "true" if apply else "false"}
    parts = [f"--{boundary}\r\nContent-Disposition: form-data; name=\"{k}\"\r\n\r\n{v}\r\n".encode() for k, v in fields.items()]
    with open(path, "rb") as f:
        content = f.read()
    parts.append(f"--{boundary}\r\nContent-Disposition: form-data; name=\"file\"; filename=\"{os.path.basename(path)}\"\r\n"
                 "Content-Type: application/vnd.openxmlformats-officedocument.spreadsheetml.sheet\r\n\r\n".encode() + content + b"\r\n")
    body = b"".join(parts) + f"--{boundary}--\r\n".encode()
    return http("POST", f"{BACTWIN}/api/buildings/{building_id}/import", body, f"multipart/form-data; boundary={boundary}")


def data_point_ids(building_id):
    status, points = http("GET", f"{BACTWIN}/api/buildings/{building_id}/datapoints")
    return {p["nodeId"] for p in points} if status == 200 else set()


def wait_for(predicate, timeout=120, step=2.0):
    end = time.time() + timeout
    while time.time() < end:
        if predicate():
            return True
        time.sleep(step)
    return False


if len(sys.argv) < 2 or not os.path.isfile(sys.argv[1]):
    raise SystemExit(__doc__)
path, keep = sys.argv[1], "--keep" in sys.argv

status, buildings = http("GET", f"{BACTWIN}/api/buildings")
building = next(b for b in buildings if b["name"] == BUILDING)
before = data_point_ids(building["id"])

# 1. Preview
status, preview = run_import(building["id"], path, apply=False)
check("preview", status == 200, f"HTTP {status}" if status != 200 else "")
if status != 200:
    print(preview)
    raise SystemExit(1)
s = preview["summary"]
check("every row is read", s["rows"] > 0 and len(preview["rows"]) == s["rows"], f"{s['rows']} rows")
check("rows are ready or explain their errors",
      all(r["status"] != "error" or any(i["severity"] == "Error" for i in r["issues"]) for r in preview["rows"]),
      f"{s['ready']} ready, {s['withWarnings']} with warnings, {s['withErrors']} with errors")
check("every place has a target", all(p["targetId"] for p in preview["places"]),
      ", ".join(f"{p['key']} -> {p['match']}" for p in preview["places"]))
ready = [r for r in preview["rows"] if r["status"] != "error"]
addresses = [(r["input"]["objectType"], r["input"]["objectInstance"]) for r in ready]
check("BACnet addresses are unique", len(addresses) == len(set(addresses)))
codes = {}
for r in preview["rows"]:
    for i in r["issues"]:
        if i["severity"] == "Error":
            codes[f"{i['field']}:{i['code']}"] = codes.get(f"{i['field']}:{i['code']}", 0) + 1
print("     error codes:", ", ".join(f"{k} x{v}" for k, v in sorted(codes.items(), key=lambda kv: -kv[1])))

# 2. Reassign a place by hand
space = next((t for t in preview["targets"] if t["classification"] == "IfcSpace"), None)
if space:
    key = preview["places"][0]["key"]
    status, moved = run_import(building["id"], path, apply=False, place_map={key: space["id"]})
    place = next(p for p in moved["places"] if p["key"] == key)
    check("a place can be reassigned", status == 200 and place["targetId"] == space["id"] and place["match"] == "Manual",
          f"{key} -> {space['name']}")

# 3. Import
started = time.time()
status, applied = run_import(building["id"], path, apply=True)
check("import", status == 200 and applied["applied"] and applied["importId"],
      f"{applied['summary']['saved']} saved, {applied['summary']['failed']} failed in {time.time() - started:.0f}s" if status == 200 else f"HTTP {status}")
saved = {r["nodeId"] for r in applied["rows"] if r["status"] in ("created", "updated", "replaced", "unchanged")}
check("only rows without errors are saved", len(saved) == len(ready) and applied["summary"]["failed"] == 0)
check("the graph confirms every imported data point", wait_for(lambda: saved <= data_point_ids(building["id"])),
      f"{len(saved)} data points")

# 4. The same import again changes nothing
status, again = run_import(building["id"], path, apply=False)
check("preview after the import: the rows exist", status == 200 and all(r["status"] in ("existing", "error") for r in again["rows"]))
status, again = run_import(building["id"], path, apply=True)
check("importing again changes nothing", status == 200 and all(r["status"] in ("unchanged", "error") for r in again["rows"]),
      ", ".join(sorted({r["status"] for r in again["rows"]})))

status, imports = http("GET", f"{BACTWIN}/api/imports?buildingId={building['id']}")
mine = next((i for i in imports if i["id"] == applied["importId"]), None)
check("the import is recorded", mine is not None and mine["createdCount"] == len(saved), json.dumps(mine)[:160] if mine else "")
http("DELETE", f"{BACTWIN}/api/imports/{again['importId']}")  # the second run created nothing

# 5. Take the import back
if not keep:
    status, revoked = http("DELETE", f"{BACTWIN}/api/imports/{applied['importId']}")
    check("take the import back", status == 200 and revoked["removed"] == len(saved), json.dumps(revoked))
    check("its data points leave the graph", wait_for(lambda: not (saved & data_point_ids(building["id"]))))
    check("the other data points stay", before <= data_point_ids(building["id"]), f"{len(before)} before")

print(f"\n{len(failures)} failure(s)" + (": " + ", ".join(failures) if failures else ""))
sys.exit(1 if failures else 0)

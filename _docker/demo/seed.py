# Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
#
# This file is part of the gaeco platform system.
#
# Use of this file is governed by the terms of the license
# in LICENSE.md at the root of this repository.
# Unauthorized copying, modification, distribution, or use of this file,
# via any medium, is strictly prohibited except as expressly permitted
# under that license.

"""Demo data of BACtwin: BACnet data points in the demo building (Medical Clinic).

Run by start.bat demo after the core demo seed of gaeco.

1. Rights of the group Admin in the demo use case: Write on every property of mont:BACtwinDataPoint.
2. The data points of datapoints.json, saved through the app as a user saves the form: the AMEV examples in
   room 1A01 and at a door of the First Floor, and a room temperature in the next rooms of that storey (by
   name; the Clinic's architecture and HVAC models hold the same rooms, each name counts once). The building
   block of the Orts-BAS takes the app's suggestion (building code), the mounting location is the room name.
   A data point the app lists at its place already is skipped (its node id is UUIDv5 of the BAS). Waits until
   the event router applied each batch; a batch that does not arrive (e.g. the router got it before the
   rights) is sent again.
"""
import json
import os
import urllib.request
from pathlib import Path
from urllib.error import HTTPError
from urllib.parse import quote

import gaeco_demo as g

BUILDING = g.DEMO_BUILDING
APP = os.environ.get("BACTWIN_URL", "http://bac-twin-server").rstrip("/")
DATA = json.loads((Path(__file__).resolve().parent / "datapoints.json").read_text(encoding="utf-8"))
DATA_POINT = "https://gaeco.ekkodale.com/ontology/mont#BACtwinDataPoint"
SEND_ATTEMPTS = 3
APPLY_SECONDS = 90


class App:
    """Calls of the BACtwin API in the demo use case (header X-Use-Case)."""

    def __init__(self, admin, use_case):
        self.admin, self.use_case = admin, use_case

    def call(self, method, path, body=None):
        headers = {"Accept": "application/json", "Authorization": f"Bearer {self.admin.get()}", "X-Use-Case": self.use_case}
        data = None
        if body is not None:
            data = json.dumps(body).encode()
            headers["Content-Type"] = "application/json"
        try:
            with urllib.request.urlopen(urllib.request.Request(f"{APP}/api{path}", data=data, headers=headers, method=method),
                                        timeout=120) as response:
                return response.status, g.parse(response.read())
        except HTTPError as error:
            return error.code, g.parse(error.read())
        except OSError as error:
            raise g.Unavailable(f"{APP}: {error}") from error

    def get(self, path):
        status, answer = self.call("GET", path)
        if status != 200:
            raise SystemExit(f"ERROR: BACtwin answered GET {path} with HTTP {status}: {g.short(answer)}")
        return answer


def rights_file(admin):
    def known():
        answer = g.access_get(admin, f"/api/Classifications/classification/{quote(DATA_POINT, safe='')}/properties")
        return answer if isinstance(answer, tuple) or answer else ("wait", "mont:BACtwinDataPoint unknown (the app's guideline)")

    properties = g.wait_until("the properties of mont:BACtwinDataPoint", known)
    return {"format": "gaeco.access-rights", "version": 1, "accessRights": [
        {"classificationId": DATA_POINT, "propertyId": p["id"], "name": p.get("name"), "right": "Write"} for p in properties]}


def building_tree(app):
    """The building tree of the demo building with its IFC models, once BACtwin's projection has it."""
    def attempt():
        status, buildings = app.call("GET", "/buildings")
        if status != 200:
            return "wait", f"GET /api/buildings: HTTP {status} {g.short(buildings)}"
        match = next((b for b in buildings if b.get("name") == BUILDING and b.get("ifcBuildings")), None)
        if match is None:
            return "wait", f"no {BUILDING} with an IFC model in BACtwin yet"
        tree = app.get(f"/buildings/{match['id']}/tree")
        return tree if tree.get("storeys") else ("wait", "its IFC model has no storey in BACtwin yet")

    return g.wait_until(f"the IFC model of {BUILDING} in BACtwin", attempt)


def target_of(tree, target):
    storey = next((s for s in tree["storeys"] if s["name"] == target["storey"]), None)
    if storey is None:
        return None
    if "space" in target:
        return next((s["id"] for s in storey["spaces"] if s["name"] == target["space"]), None)
    elements = sorted((e for e in storey["elements"] if e["classification"] == target["elementClass"]), key=lambda e: e["name"])
    return elements[0]["id"] if elements else None


def planned(tree):
    """[(name, target id, input)] of every data point the demo has."""
    rows, used = [], set()
    for point in DATA["dataPoints"]:
        target = target_of(tree, point["target"])
        if target is None:
            g.log(f"  {point['name']}: the IFC model has no {' / '.join(point['target'].values())}, skipped")
            continue
        rows.append((point["name"], target, point["input"]))
        used.add(point["target"].get("space"))
    room = DATA["roomTemperature"]
    instance = room["firstObjectInstance"]
    spaces = sorted((s for storey in tree["storeys"] if storey["name"] == room["storey"] for s in storey["spaces"]),
                    key=lambda s: s["name"])
    for space in spaces:
        if instance - room["firstObjectInstance"] >= room["rooms"]:
            break
        if space["name"] in used:
            continue
        used.add(space["name"])
        description = room["description"].format(space=space["name"])
        blocks = [location_code(space["name"]) if i == 1 else block for i, block in enumerate(room["input"]["ortsBlocks"])]
        rows.append((description, space["id"], {**room["input"], "objectInstance": instance, "description": description,
                                                "ortsBlocks": blocks}))
        instance += 1
    return rows


def location_code(space_name):
    """The mounting location block of the Orts-BAS: the room name, letters and digits only, at most 6."""
    return "".join(c for c in space_name.upper() if c.isascii() and c.isalnum())[:6]


def form_input(app, target, values):
    """The input with the Orts-BAS blocks left empty taken from the app's suggestion; and the data points at the target."""
    context = app.get(f"/targets/{target}/datapoints")
    suggestions = [s.get("value") for s in context["ortsSuggestions"]]
    blocks = [block if block is not None else (suggestions[i] if i < len(suggestions) else None)
              for i, block in enumerate(values["ortsBlocks"])]
    return {**values, "ortsBlocks": blocks}, {p["nodeId"] for p in context["dataPoints"]}


def save(app, name, target, values):
    """Saves the data point unless BACtwin lists it at the target; returns the batch id or None."""
    values, existing = form_input(app, target, values)
    status, check = app.call("POST", f"/targets/{target}/datapoints/check", {"input": values})
    if status != 200:
        raise SystemExit(f"ERROR: BACtwin answered the check of '{name}' with HTTP {status}: {g.short(check)}")
    if check["nodeId"] in existing:
        return None
    if check["hasErrors"]:
        raise SystemExit(f"ERROR: '{name}' does not pass the checks of BACtwin: {g.short(check['issues'])}")
    status, saved = app.call("POST", f"/targets/{target}/datapoints", {"input": values})
    if status != 200:
        raise SystemExit(f"ERROR: BACtwin refused to save '{name}' with HTTP {status}: {g.short(saved)}")
    g.log(f"  {name}: {saved['status']} ({saved['bas']})")
    return saved.get("batchId")


def late(app, batches):
    """The batches the event router has not applied within APPLY_SECONDS (a rejected one is never applied)."""
    waiting = set(batches)

    def attempt():
        for batch in list(waiting):
            status, _ = app.call("GET", f"/batches/{batch}")
            if status == 200:
                waiting.discard(batch)
        return True if not waiting else ("wait", f"{len(waiting)} of {len(batches)} batches not applied yet")

    g.wait_until("the event router to apply the batches", attempt, timeout=APPLY_SECONDS, fatal=False)
    return waiting


def data_point_ids(node):
    """The ids of the data points anywhere in the building tree."""
    if isinstance(node, list):
        return set().union(*map(data_point_ids, node)) if node else set()
    if not isinstance(node, dict):
        return set()
    return set(node.get("dataPointIds") or []).union(*(data_point_ids(v) for v in node.values() if isinstance(v, (list, dict))))


def main():
    admin = g.Admin(["core-use-case", "core-access", "app-bac-twin"])
    use_case = g.use_case_id(admin)
    g.wait_for_http("the BACtwin server", f"{APP}/health")
    app = App(admin, use_case)
    g.log(f"Demo data of BACtwin in '{g.USE_CASE}' for {BUILDING}.")

    g.log("[1/2] Rights of the group Admin on BACtwin data points")
    g.import_rights(admin, use_case, rights_file(admin))

    g.log("[2/2] Data points")
    rows = planned(building_tree(app))
    for attempt in range(1, SEND_ATTEMPTS + 1):
        batches = [batch for name, target, values in rows if (batch := save(app, name, target, values))]
        if not batches:
            break
        missing = late(app, batches)
        if not missing:
            g.log(f"  {len(batches)} batches applied")
            break
        if attempt == SEND_ATTEMPTS:
            raise SystemExit(f"ERROR: {len(missing)} batches not applied within {APPLY_SECONDS} s. "
                             "The plugin Event Router shows whether they were rejected and why.")
        g.log(f"  {len(missing)} batches not applied, sending what is missing again")

    tree = app.get(f"/buildings/{building_tree(app)['id']}/tree")
    count = len(data_point_ids(tree))
    g.log(f"  {BUILDING}: {count} of the {len(rows)} demo data points in the building tree")
    g.log(f"Done. Open http://localhost:5000, app BACtwin, building {BUILDING}.")


if __name__ == "__main__":
    main()

# Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
#
# This file is part of the gaeco platform system.
#
# Use of this file is governed by the terms of the license
# in LICENSE.md at the root of this repository.
# Unauthorized copying, modification, distribution, or use of this file,
# via any medium, is strictly prohibited except as expressly permitted
# under that license.

"""Gives a running local gaeco v3 stack the access rules BACtwin needs.

    python -I tools/seed-bactwin.py [rights] [verify]      (default: both)

The models (mont-bactwin.ttl, mont-bactwin.guideline) are not seeded: they ship in the package under
_docker/gaeco/ and the platform installs them with the app; mont itself is a core model.

  rights   The group Admin gets, in use case Demo, the class rule Write on mont:BACtwinDataPoint and
           Read on the places the app shows and links data points to (IBPDI Portfolio and Building,
           IfcProject, IfcSite, IfcBuilding, IfcBuildingStorey, IfcSpace), one per guideline that holds the
           class (PATCH api/AccessRules/usecase/{id}/usergroup/{id} of the AccessService). A class rule covers
           the class and its properties; the AccessService expands it and publishes the rights. The event
           router publishes to the use case only the nodes it may read, and takes a batch of BACtwin only if
           the use case may write the data point and read the other end of each mont:isAbout. A class rule
           of the group that grants at least the needed right is left alone, so nothing is lowered. Elements
           (mont:isAbout to a component) need Read on their classes as well; their seed brings it.
  verify   prints the guideline that defines the data point, the rules of the group on every class and
           what BACtwin reads in the use case (GET /api/status of the app, header X-Use-Case).

Every call goes the way the browser goes: the user's token of the PluginHost's login client is
exchanged by the PluginHost (POST api/plugins/{client}/token) for one of the service's client
(core-access, app-bac-twin), whose audience and client roles the service checks. The AccessService
changes rules only for its client role admin, which the group Admin holds.

Idempotent; stdlib only. Settings via environment: GAECO_KEYCLOAK, GAECO_PLUGINHOST, GAECO_ACCESS,
GAECO_BACTWIN, GAECO_USE_CASE (name, default Demo), GAECO_ADMIN_GROUP.
"""

import json
import os
import sys
import time
import urllib.parse
import urllib.request
from urllib.error import HTTPError

KEYCLOAK = os.environ.get("GAECO_KEYCLOAK", "http://localhost:9345")
PLUGINHOST = os.environ.get("GAECO_PLUGINHOST", "http://localhost:5240")
ACCESS = os.environ.get("GAECO_ACCESS", "http://localhost:5131")
BACTWIN = os.environ.get("GAECO_BACTWIN", "http://localhost:5670")
USE_CASE_NAME = os.environ.get("GAECO_USE_CASE", "Demo")
ADMIN_GROUP = os.environ.get("GAECO_ADMIN_GROUP", "afc11091-e386-4490-9ea9-00eb02fe6b7f")  # /Admin in the shipped realm
ACCESS_CLIENT = "core-access"
BACTWIN_CLIENT = "app-bac-twin"
WRITE, READ = "Write", "Read"

DATA_POINT = "https://gaeco.ekkodale.com/ontology/mont#BACtwinDataPoint"
IFC = "https://identifier.buildingsmart.org/uri/buildingsmart/ifc/4.3/class/"
IBPDI = "https://ibpdi.org/ontology/2.0/"
# What the app shows and links data points to (GraphVocabulary of the server); read only, the app never writes them.
PLACES = [IBPDI + "Portfolio", IBPDI + "Building", IFC + "IfcProject", IFC + "IfcSite", IFC + "IfcBuilding",
          IFC + "IfcBuildingStorey", IFC + "IfcSpace"]
CLASSES = {DATA_POINT: WRITE, **{cls: READ for cls in PLACES}}

_tokens = {}


def user_token():
    """The admin's token of the PluginHost's login client, as the browser holds it."""
    form = urllib.parse.urlencode({
        "grant_type": "password", "client_id": "core-plugin-host-client",
        "username": "admin", "password": "admin"}).encode()
    with urllib.request.urlopen(f"{KEYCLOAK}/realms/gaeco/protocol/openid-connect/token", form, timeout=30) as r:
        return json.load(r)["access_token"]


def token(client):
    """A token of the service's client, exchanged by the PluginHost; kept for two minutes."""
    value, at = _tokens.get(client, (None, 0.0))
    if value and time.time() - at < 120:
        return value
    # No body, so no content type: the token to exchange is the one in the header.
    req = urllib.request.Request(f"{PLUGINHOST}/api/plugins/{client}/token", method="POST",
                                 headers={"Authorization": f"Bearer {user_token()}"})
    try:
        with urllib.request.urlopen(req, timeout=30) as r:
            value = json.load(r)["access_token"]
    except HTTPError as e:
        raise SystemExit(f"token of {client}: HTTP {e.code} {e.read().decode('utf-8', 'replace')[:300]} "
                         "- is the app installed and admin in the group Admin?")
    _tokens[client] = (value, time.time())
    return value


def call(client, url, method="GET", body=None, timeout=120, missing=False, use_case=None):
    """JSON over HTTP with a token of the client; missing=True: None for 404; use_case: the header X-Use-Case."""
    data = json.dumps(body).encode() if body is not None else None
    headers = {"Authorization": f"Bearer {token(client)}", "Accept": "application/json"}
    if use_case:
        headers["X-Use-Case"] = use_case
    # Only with a body: the FastEndpoints services answer a GET that names a JSON body with 400.
    if data is not None:
        headers["Content-Type"] = "application/json"
    req = urllib.request.Request(url, data=data, method=method, headers=headers)
    try:
        with urllib.request.urlopen(req, timeout=timeout) as r:
            text = r.read().decode("utf-8-sig")
            return json.loads(text) if text.strip()[:1] in "[{" else text
    except HTTPError as e:
        if missing and e.code == 404:
            return None
        raise SystemExit(f"{method} {url}: HTTP {e.code} {e.read().decode('utf-8', 'replace')[:500]}")


def use_case_id():
    for u in call(ACCESS_CLIENT, f"{ACCESS}/api/UseCases"):
        if u["name"] == USE_CASE_NAME:
            return u["id"]
    raise SystemExit(f"use case {USE_CASE_NAME} not found in the AccessService - is the stack seeded?")


def guideline_of(classification):
    """The guideline that defines the class, with its detail; it reaches the AccessService through Kafka."""
    quoted = urllib.parse.quote(classification, safe="")
    for _ in range(60):
        guidelines = call(ACCESS_CLIENT, f"{ACCESS}/api/Guidelines")
        # The package's guideline first; any other one that defines the class does as well.
        for g in sorted(guidelines, key=lambda g: "bactwin" not in (g.get("name") or "").lower()):
            detail = call(ACCESS_CLIENT, f"{ACCESS}/api/Guidelines/{g['id']}/classifications/{quoted}/detail", missing=True)
            if detail:
                return g, detail
        time.sleep(5)
    raise SystemExit(f"no guideline defines {classification} - is the package app-bac-twin installed?")


def short(classification):
    return classification.rsplit("#", 1)[-1].rsplit("/", 1)[-1]


def holders():
    """{class: {ids of the guidelines that hold it}} as the AccessService knows them."""
    held = {}
    for _ in range(60):  # the guidelines reach the AccessService through Kafka
        held = {}
        for g in call(ACCESS_CLIENT, f"{ACCESS}/api/Guidelines"):
            for c in call(ACCESS_CLIENT, f"{ACCESS}/api/Guidelines/{g['id']}/classes"):
                if c["id"] in CLASSES:
                    held.setdefault(c["id"], set()).add(g["id"])
        if len(held) == len(CLASSES):
            return held
        time.sleep(5)
    missing = sorted(set(CLASSES) - set(held))
    if DATA_POINT in missing:
        raise SystemExit(f"no guideline defines {DATA_POINT} - is the package app-bac-twin installed?")
    print(f"note: no guideline holds {', '.join(short(c) for c in missing)} - BACtwin cannot show or link them")
    return held


def class_rules(uc):
    """{(guideline id, class): right} of the group's class rules; the right as a name (Write = 1, Read = 2)."""
    rules = call(ACCESS_CLIENT, f"{ACCESS}/api/AccessRules/usecase/{uc}")["rules"]
    return {(r["guidelineId"].lower(), r["classificationId"]): {1: WRITE, 2: READ}.get(r["right"], r["right"])
            for r in rules if r.get("classificationId") and not r.get("propertyId")
            and r["userGroupId"].lower() == ADMIN_GROUP.lower()}


def rights(uc):
    held = holders()
    have = class_rules(uc)

    def enough(right, needed):
        return right == WRITE or (right == READ and needed == READ)

    changes = [{"guidelineId": g, "classificationId": cls, "right": needed}
               for cls, needed in CLASSES.items() for g in sorted(held.get(cls, ()))
               if not enough(have.get((g.lower(), cls)), needed)]
    if not changes:
        print(f"{USE_CASE_NAME}: Admin already has the rules on all {len(held)} classes")
        return
    result = call(ACCESS_CLIENT, f"{ACCESS}/api/AccessRules/usecase/{uc}/usergroup/{ADMIN_GROUP}", "PATCH",
                  {"changes": changes}, timeout=300)
    print(f"{USE_CASE_NAME}: {len(changes)} class rules for Admin set "
          f"({', '.join(short(c['classificationId']) + ' ' + c['right'] for c in changes)}; "
          f"{result.get('added', 0)} added, {result.get('changed', 0)} changed); "
          "the AccessService expands and publishes them")


def verify(uc):
    guideline, detail = guideline_of(DATA_POINT)
    properties = [p["id"] for s in detail.get("propertySets", []) for p in s.get("properties", [])]
    properties += [p["id"] for p in detail.get("standaloneProperties", [])]
    print(f"AccessService: {DATA_POINT} in guideline {guideline['name']} ({guideline['id']}), {len(properties)} properties")
    have = class_rules(uc)
    for cls, needed in CLASSES.items():
        rights_of = sorted({right for (_, c), right in have.items() if c == cls})
        ok = WRITE in rights_of or (needed == READ and READ in rights_of)
        print(f"  {'ok' if ok else 'MISSING':7} {USE_CASE_NAME} {short(cls)} (needs {needed}): "
              + (", ".join(rights_of) or "no class rule of the group Admin - run the step rights"))
    status = call(BACTWIN_CLIENT, f"{BACTWIN}/api/status", use_case=uc)
    print(f"BACtwin: {status['nodes']} nodes, {status['edges']} relations, {status['dataPoints']} data points, "
          f"graph caught up: {status['caughtUp']}")


if __name__ == "__main__":
    steps = sys.argv[1:] or ["rights", "verify"]
    if unknown := set(steps) - {"rights", "verify"}:
        raise SystemExit(f"unknown step(s) {', '.join(sorted(unknown))}; steps: rights, verify")
    use_case = use_case_id()
    if "rights" in steps:
        rights(use_case)
    if "verify" in steps:
        verify(use_case)

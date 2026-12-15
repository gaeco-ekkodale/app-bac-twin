# Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
#
# This file is part of the gaeco platform system.
#
# Use of this file is governed by the terms of the license
# in LICENSE.md at the root of this repository.
# Unauthorized copying, modification, distribution, or use of this file,
# via any medium, is strictly prohibited except as expressly permitted
# under that license.

"""Extracts the BACtwin catalog (enum values for the BAS blocks, BACnet object types, object
templates) from the AMEV BACtwin libraries into ontology/bactwin-catalog.json.

Usage:
    pip install openpyxl
    python -I tools/BactwinCatalog/extract_bactwin_catalog.py <BACtwin_2026_Bibliotheken_final1.zip> [out.json]

Source: AMEV BACtwin 2026 (Empfehlung Nr. 174, AMEV1.2, 22.03.2026),
https://www.amev-online.de/AMEVInhalt/Planen/Gebaeudeautomation/BACtwin/
  Bibliothek 1, sheet "3 Gewerke"          -> block 1 (trade letters)
  Bibliothek 1, sheet "4.2 BAS UUID de-en" -> blocks 1-8 (abbreviation, designation de/en, UUID, status)
  Bibliothek 2, sheet "8 BACtwin_Objects_DE" -> object templates (id, object type, UUID)

Quirks handled (see UC-6, 2.7):
  - sheet 4.2: block 1 rows are shifted (cost group in the "Kuerzel" column, VDI abbreviation next to it)
  - "###" (block "1,2,3,4,5,6", "nicht definiert") is the filler, not a value -> not exported
  - block 4 is split into medium (2 chars, entries "XX~") and position (1 char, placeholder entries
    "%%X"). Entries that are neither are exported as medium "fixed" codes (e.g. SRV, L12, DOP, [nnn],
    n00) which take no separate position. Explicit medium+position combinations of the sheet are
    exported as "combinations" with their own UUID.

The property list (IRIs, types, ranges) is part of the output, so the guideline generator and the
TTL generator read one single source.
"""

import io
import json
import os
import re
import sys
import zipfile

from openpyxl import load_workbook

MONT = "https://gaeco.ekkodale.com/ontology/mont#"
CLASS_LOCAL = "BACtwinDataPoint"
NAME_IRI = "https://gaeco.ekkodale.com/ontology/mont/BACtwinDataPoint/Name"
BACNET_INSTANCE_MAX = "4194302"  # 22 bit, 4194303 is reserved (unconfigured / wildcard)

SOURCE = {
    "title": "AMEV BACtwin 2026 - BACtwin in oeffentlichen Gebaeuden, Empfehlung Nr. 174",
    "version": "AMEV1.2",
    "date": "2026-03-22",
    "url": "https://www.amev-online.de/AMEVInhalt/Planen/Gebaeudeautomation/BACtwin/",
}

BLOCKS = {
    1: ("bactwinGewerk", "BAS 1 Gewerk"),
    2: ("bactwinAnlage", "BAS 2 Anlage"),
    3: ("bactwinBaugruppe", "BAS 3 Baugruppe"),
    5: ("bactwinAggregat", "BAS 5 Aggregat"),
    6: ("bactwinBetriebsmittel", "BAS 6 Betriebsmittel"),
    7: ("bactwinFunktion", "BAS 7 BM-Funktion"),
    8: ("bactwinErweiterung", "BAS 8 BM-Funktion Erweiterung"),
}


def s(v):
    return "" if v is None else str(v).strip()


def open_book(zf, pattern):
    name = next(n for n in zf.namelist() if re.search(pattern, n))
    return name, load_workbook(io.BytesIO(zf.read(name)), read_only=True, data_only=True)


def item(code, de, content_de, code_en, en, content_en, uuid, status, **extra):
    values = {
        "de": de,
        "contentDe": content_de,
        "codeEn": code_en,
        "en": en,
        "contentEn": content_en,
        "amevUuid": uuid,
        "status": status,
    }
    values.update({k: v for k, v in extra.items() if v != ""})
    return {"name": code, "values": {k: v for k, v in values.items() if v != ""}}


def main():
    if len(sys.argv) < 2:
        raise SystemExit(__doc__)
    here = os.path.dirname(os.path.abspath(__file__))
    out = sys.argv[2] if len(sys.argv) > 2 else os.path.join(here, "..", "..", "ontology", "bactwin-catalog.json")

    zf = zipfile.ZipFile(sys.argv[1])
    lib1_name, lib1 = open_book(zf, r"Bibliothek1.*\.xlsx$")
    lib2_name, lib2 = open_book(zf, r"Bibliothek2.*\.xlsx$")

    # trade letters (sheet 3)
    letters = {}
    for r in lib1["3 Gewerke"].iter_rows(values_only=True):
        if r and isinstance(r[1], (int, float)):
            letters[str(int(r[1]))] = (s(r[3]), s(r[9]))  # (VDI letter de, letter en)

    enums = {local: [] for local, _ in BLOCKS.values()}
    medium, position, combinations = [], [], []
    rows = [r for r in list(lib1["4.2 BAS UUID de-en"].iter_rows(values_only=True))[1:] if r and r[0] is not None]
    for r in rows:
        block = s(r[0])
        if block == "1":
            kg = str(int(r[1]))
            letter_de, letter_en = letters.get(kg, ("", ""))
            enums["bactwinGewerk"].append(item(kg, s(r[3]), "", s(r[5]), s(r[6]), "", s(r[7]), s(r[8]),
                                               vdi=s(r[2]), letter=letter_de, letterEn=letter_en))
            continue
        if not block.isdigit():  # "1,2,3,4,5,6" -> ### filler
            continue
        code = s(r[1])
        it = item(code, s(r[2]), s(r[3]), s(r[4]), s(r[5]), s(r[6]), s(r[7]), s(r[8]))
        if block == "4":
            if code.startswith("%%"):
                it["name"] = code[2]
                it["values"]["placeholder"] = code
                position.append(it)
            elif code.endswith("~") and len(code) == 3:
                it["name"] = code[:2]
                it["values"]["kind"] = "medium"
                medium.append(it)
            else:
                combinations.append(it)
            continue
        enums[BLOCKS[int(block)][0]].append(it)

    media = {m["name"] for m in medium}
    pos = {p["name"] for p in position}
    fixed = []
    for c in combinations:
        code = c["name"]
        phase = code[0] == "L" and code[1].isdigit()  # L1N, L12 ...: phase pairs, N = neutral, not "aussen"
        if code[:2] in media and code[2] in pos and not phase:
            c["values"]["medium"], c["values"]["position"] = code[:2], code[2]
        else:  # not decomposable -> fixed medium code without separate position
            c["values"]["kind"] = "pattern" if code == "[nnn]" else "fixed"
            fixed.append(c)
    medium.extend(fixed)
    combinations = [c for c in combinations if "medium" in c["values"]]
    # medium -> explicitly listed positions (for the app's combination check)
    for m in medium:
        listed = sorted(c["values"]["position"] for c in combinations if c["values"]["medium"] == m["name"])
        if listed:
            m["values"]["listedPositions"] = ",".join(listed)
    position.append({"name": "~", "values": {"de": "keine Position", "en": "no position", "kind": "none"}})

    # object templates (Bibliothek 2, sheet 8)
    templates, object_types = [], []
    for r in list(lib2["8 BACtwin_Objects_DE"].iter_rows(values_only=True))[1:]:
        if not r or not s(r[3]):
            continue
        templates.append({"name": s(r[3]), "values": {
            "objectType": s(r[4]), "de": s(r[5]), "amevUuid": s(r[2]), "objSort": s(r[1]), "status": s(r[0])}})
        if s(r[4]) not in object_types:
            object_types.append(s(r[4]))
    for t in templates:
        t["values"] = {k: v for k, v in t["values"].items() if v != ""}

    def enum_prop(local, name, items, desc):
        return {"local": local, "name": name, "type": "enum", "description": desc, "items": items}

    def int_prop(local, name, lo, hi, desc):
        return {"local": local, "name": name, "type": "integer", "min": lo, "max": hi, "description": desc}

    def str_prop(local, name, desc, iri=None):
        p = {"local": local, "name": name, "type": "string", "description": desc}
        if iri:
            p["iri"] = iri
        return p

    nr = "Nummer, zweistellig im BAS (einstellig per Betreibervorgabe), 1-99."
    properties = [
        str_prop("bactwinBas", "BAS", "Gesamt-BAS (Orts-BAS + BACtwin-BAS) = BACnet Object_Name. Portfolioweit eindeutig."),
        str_prop("bactwinOrtsBas", "Orts-BAS", "Nutzerspezifischer Orts-BAS laut Betreibervorgabe (AMEV 2.1.10), vom Nutzer aus der Ortskette umgeformt."),
        enum_prop("bactwinGewerk", "BAS 1 Gewerk", enums["bactwinGewerk"], "Kostengruppe DIN 276-1; Values: vdi, letter."),
        enum_prop("bactwinAnlage", "BAS 2 Anlage", enums["bactwinAnlage"], "Anlagen-Kuerzel."),
        int_prop("bactwinAnlageNr", "BAS 2 Anlage Nr", "1", "99", nr),
        int_prop("bactwinTeilanlageNr", "BAS 2.1 Teilanlage Nr", "0", "99", "Teilanlage (00 = Gesamtanlage), optional."),
        enum_prop("bactwinBaugruppe", "BAS 3 Baugruppe", enums["bactwinBaugruppe"], "Baugruppen-Kuerzel."),
        int_prop("bactwinBaugruppeNr", "BAS 3 Baugruppe Nr", "1", "99", nr),
        enum_prop("bactwinMedium", "BAS 4 Medium", medium, "Medium (2 Zeichen) oder festes Kuerzel (kind=fixed, ohne Position). listedPositions = in AMEV explizit gelistete Positionen."),
        enum_prop("bactwinPosition", "BAS 4 Position", position, "Position (3. Zeichen), '~' = keine Position."),
        enum_prop("bactwinAggregat", "BAS 5 Aggregat", enums["bactwinAggregat"], "Aggregat-Kuerzel."),
        int_prop("bactwinAggregatNr", "BAS 5 Aggregat Nr", "1", "99", nr),
        enum_prop("bactwinBetriebsmittel", "BAS 6 Betriebsmittel", enums["bactwinBetriebsmittel"], "Betriebsmittel-Kuerzel."),
        int_prop("bactwinBetriebsmittelNr", "BAS 6 Betriebsmittel Nr", "1", "99", nr),
        enum_prop("bactwinFunktion", "BAS 7 BM-Funktion", enums["bactwinFunktion"], "BM-Funktions-Kuerzel."),
        int_prop("bactwinFunktionNr", "BAS 7 BM-Funktion Nr", "1", "99", nr),
        enum_prop("bactwinErweiterung", "BAS 8 Erweiterung", enums["bactwinErweiterung"], "TL / EE / ZP, optional."),
        enum_prop("bacnetObjectType", "BACnet Object Type", [{"name": t, "values": {}} for t in object_types], "Objekttyp laut AMEV-Profil AS-C/AS-D."),
        int_prop("bacnetDeviceInstance", "BACnet Device Instance", "0", BACNET_INSTANCE_MAX, "Device-Instanz der Automationsstation."),
        int_prop("bacnetObjectInstance", "BACnet Object Instance", "0", BACNET_INSTANCE_MAX, "Instanznummer des Objekts (Object_Identifier)."),
        enum_prop("bactwinObjectTemplate", "BACtwin Objekt-Template", templates, "Objekt-Template-Kennung (Bibliothek 2); Values: objectType, amevUuid."),
        str_prop("bactwinDescription", "Description", "BACnet Description (Klartext, AMEV 2.1.11)."),
        str_prop("bacnetEndpoint", "BACnet Endpoint", "Referenz auf den BACnet-Stack bzw. BACnet/WS (nur Verweis, keine Werte)."),
        str_prop("bactwinVersion", "BACtwin Version", "Version der BACtwin-Bibliothek, z. B. 'BACtwin 2026 AMEV1.2'."),
        str_prop("Name", "Name", "Anzeigename (InstanceNaming: Identifier endet auf /Name).", iri=NAME_IRI),
    ]
    # mandatory in every BACtwin-BAS / BACnet address; blocks 3-6 and 8 may be empty (##### / no extension)
    required = {"bactwinBas", "bactwinOrtsBas", "bactwinGewerk", "bactwinAnlage", "bactwinAnlageNr",
                "bactwinFunktion", "bactwinFunktionNr", "bacnetObjectType", "bacnetDeviceInstance",
                "bacnetObjectInstance"}
    for p in properties:
        p.setdefault("iri", MONT + p["local"])
        p["required"] = p["local"] in required

    catalog = {
        "generatedBy": "tools/BactwinCatalog/extract_bactwin_catalog.py",
        "source": dict(SOURCE, files=[os.path.basename(lib1_name), os.path.basename(lib2_name)]),
        "classification": {"iri": MONT + CLASS_LOCAL, "code": CLASS_LOCAL, "name": "BACtwin Data Point"},
        "properties": properties,
        "medium4Combinations": combinations,
    }
    os.makedirs(os.path.dirname(os.path.abspath(out)), exist_ok=True)
    with open(out, "w", encoding="utf-8", newline="\n") as f:
        json.dump(catalog, f, ensure_ascii=False, indent=1)
    counts = {p["local"]: len(p["items"]) for p in properties if p["type"] == "enum"}
    print(f"wrote {out}")
    for k, v in counts.items():
        print(f"  {k:24} {v}")
    print(f"  medium4Combinations      {len(combinations)}")


if __name__ == "__main__":
    main()

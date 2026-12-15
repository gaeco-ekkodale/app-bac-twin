# Data model

## Model

| Item | IRI |
|---|---|
| Class | `https://gaeco.ekkodale.com/ontology/mont#BACtwinDataPoint` (⊑ `mont:DigitalResource`) |
| Relation | `https://gaeco.ekkodale.com/ontology/mont#isAbout` → IfcBuilding, IfcBuildingStorey, IfcSpace, IfcElement and all their subclasses (listed explicitly) |
| Properties | `mont#bactwinBas`, `bactwinOrtsBas`, `bactwinGewerk`, `bactwinAnlage(Nr)`, `bactwinTeilanlageNr`, `bactwinBaugruppe(Nr)`, `bactwinMedium`, `bactwinPosition`, `bactwinAggregat(Nr)`, `bactwinBetriebsmittel(Nr)`, `bactwinFunktion(Nr)`, `bactwinErweiterung`, `bacnetObjectType`, `bacnetDeviceInstance`, `bacnetObjectInstance`, `bactwinObjectTemplate`, `bactwinDescription`, `bacnetEndpoint`, `bactwinVersion`, `…/mont/BACtwinDataPoint/Name` (= BAS) |

The ontology and the guideline ship in the package (`_docker/gaeco/`, `packageFiles` in
`manifest.yaml`); `mont` itself is a core model. Details and generators:
[../../ontology/README.md](../../ontology/README.md).

## Operator specification

Per `ibpdi:Portfolio`, stored in the app's database (`operator_spec`). The default is AMEV example
library 1, sheet 4.1: Orts-BAS `building id (6, from the IBPDI BuildingCode) _ mounting place (6, storey
number and room) _ information source (5, R0001)`, trade numeric, sub-plants on, extension as a block of
its own (`_TL`), two-digit numbering, total length ≤ 64.

## Storage

The app's PostgreSQL holds the two projections (`graph_*`, `usecase_*`), the operator specifications
(`operator_spec`), the imports (`data_point_import`, `data_point_import_item`) and an audit of every save
(`data_point_audit`). Migrations run at startup.

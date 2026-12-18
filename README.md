<div align="center">
  <img src="https://raw.githubusercontent.com/gaeco-ekkodale/.github/main/assets/gaeco_logo_horizontal_color.png" width="200" alt="gaeco logo">

  # app-bac-twin

  <em>BACnet data points, addressed by the AMEV BACtwin BAS key, linked to buildings, storeys, spaces and elements of the gaeco graph.</em>

  [![License](https://img.shields.io/badge/license-fair--code-blue.svg)](LICENSE.md)
  [![Version](https://img.shields.io/github/v/release/gaeco-ekkodale/app-bac-twin)](../../releases)

  [gaeco-ekkodale Organization](https://github.com/gaeco-ekkodale) · [All Repos](https://github.com/orgs/gaeco-ekkodale/repositories)
</div>

---

gaeco (Graphs for Architecture, Engineering, Construction, Operations) is an event-driven microservice platform for BIM data management. It translates external building-industry standards (IFC, IBPDI, Brick Schema, ASHRAE 223 and others) into a shared, versioned classification and relationship model (Guideline + Ontology) and exposes consistent, graph-based building data (Instance) across use cases and departments — without forcing every consumer onto one rigid schema. Built for organizations managing building/portfolio data across disconnected departmental systems (construction, facilities management, leasing, accounting) that need automatic, reliable data propagation instead of manual, error-prone hand-offs.

> This project is licensed under the [Source Available](LICENSE.md). Source code is viewable and usable; commercial use is restricted.

# BACtwin

BACtwin links BACnet data points to buildings, storeys, spaces and elements of the gaeco graph. A data
point is addressed by its user addressing key (BAS) after AMEV BACtwin 2026 (recommendation no. 174).
The user picks a place, gets the location part of the key proposed from the graph, chooses the function
blocks from the AMEV selection lists and enters the BACnet address; the app checks every field and
writes one node `mont:BACtwinDataPoint` per BACnet object, linked to the place with `mont:isAbout`. An
AKS list export can be imported in one go. The viewer **BACnet** shows the data points of the selected
object next to every other app.

## Run it

BACtwin is an app of the gaeco platform: the AppOrchestrator installs it as a package, and it needs the
platform running. Start with the [gaeco quick start](https://github.com/gaeco-ekkodale/gaeco). After the
install an admin assigns use cases to BACtwin (Platform Config) and gives them Read on the places and
Write on `mont#BACtwinDataPoint` (Access rights).

## Develop locally

With the gaeco platform running locally (PlatformConfig Server in local mode), from the repository root:

| Command | Effect |
|---|---|
| `start.bat 1 [channel]` | starts the app from images without a build, uploads the models |
| `start.bat 2` | builds the images from the local source, starts the app, uploads the models |
| `start.bat 3` | builds the images only |
| `start.bat nobuild` | mode 1 with the tags in `_docker/.env` |
| `start.bat models` | only uploads the models (`_docker/gaeco/`) |
| `start.bat demo` | demo data: rights of the group Admin and sample data points in the demo use case |

`start.bat demo` takes the stack's values from the `.env` of the gaeco repository and the helper
`gaeco_demo` from its `demodata/lib`: set `GAECO_EXT_DIR` to the gaeco repository (default `../gaeco`,
then `../gaeco-ext`).

The channel picks the images of mode 1: `1` latest-dev, `2` latest-test, `3` latest, `4` the tags in
`_docker/.env`. Missing arguments are asked for; modes 1 and 2 offer a clean start that deletes the
app's data. A missing `_docker/.env` is created from `.env.example`. Before the first build copy
`_docker/nuget.config.example` to `_docker/nuget.config` and paste a GitHub token with `read:packages` (the
`Gaeco.*` packages come from GitHub Packages).

The app is `_docker/docker-compose.yml` plus `_docker/docker-compose.override.yml` (local ports, build
from source):

| Service | Local address |
|---|---|
| `bac-twin-server` | http://localhost:5670 (Swagger `/swagger` in Development) |
| `bac-twin-client` (App) | http://localhost:3170 |
| `bac-twin-viewer` (Viewer) | – |
| `bac-twin-postgres` | localhost:5497 |

Tests: `dotnet test Gaeco.BacTwin.sln`; `cd Client && npm test`. Server or client alone, configuration
and tools: [docs/developer/05-development.md](docs/developer/05-development.md).

## Documentation

| | |
|---|---|
| [docs/user/](docs/user/README.md) | What a user does in BACtwin, step by step |
| [docs/developer/](docs/developer/README.md) | Architecture, interfaces (graph, REST API), data model, configuration, development, checks, mass import |
| [ontology/README.md](ontology/README.md) | The AMEV catalog, the ontology and the guideline, and their generators |
| [_docker/README.md](_docker/README.md) | The package, as the App Registry shows it |

How to write a gaeco app: [modules guide](https://github.com/gaeco-ekkodale/gaeco/tree/main/docs/developer/modules).

# Architecture

## Parts

| Part | Path | Tech | Compose service | Local port |
|---|---|---|---|---|
| Server | `Server/` | .NET 10, FastEndpoints, EF Core (PostgreSQL), `Gaeco.Graph.Contracts`, `Gaeco.Graph.Projection`, `Gaeco.UseCase.Projection` | `bac-twin-server` | 5670 |
| App (MFE) | `Client/` | React 19, Vite, `@module-federation/vite`, module `BactwinApp` | `bac-twin-client` | 3170 |
| Viewer (MFE) | `Client/` (same image) | module `BactwinViewer` | `bac-twin-viewer` | – |
| Database | – | PostgreSQL 18 | `bac-twin-postgres` | 5497 |

Server projects: `Api` (endpoints, inbox writer, projection hooks, progress hub, services), `Domain`
(read models, building tree, `Bactwin/`: catalog, BAS codec, checks, operator specification, Orts-BAS
proposal, save and removal planners), `Infrastructure` (`BactwinDbContext` with the tables of the two
projection packages, migrations, repositories), `Api.Tests` (xUnit).

The server image embeds `ontology/bactwin-catalog.json`; its Docker context is the repository root.

Data flow: the server reads the graph of the assigned use cases from Kafka into its own PostgreSQL
(projection packages), answers the client from there, and writes data points as change batches into
its inbox; the event router applies them. See [Interfaces](02-interfaces.md).

## Client

A Module Federation remote `assets/remoteEntry.js` with two modules, each registered by its own
container:

- `BactwinApp`: menu entry "BACtwin", route `BACTWIN_MOUNT_ROUTE` (default `/bactwin`).
- `BactwinViewer`: the viewer "BACnet" in the PluginHost's viewer bar for every IFC class and
  `mont#BACtwinDataPoint` (label `app.mfe.viewer.classifications`); its indicator counts the incoming
  `mont:isAbout`. It shows the data points of the selected building object, or the selected data point.

The app's header offers the use cases assigned to BACtwin; every query and action works in the chosen
one. A building object chosen in the app becomes the host's selection with its use case, so the viewers
follow it; a selection from outside opens that object if it belongs to the chosen use case. The viewer
looks in the selection's use case, or in every assigned one when the selection names none, and follows
the progress hub, so a data point saved in the app appears there without reselecting. Colours come
from the host (`--app-color-*`). The client's nginx serves `remoteEntry.js` with `no-cache`.

## Platform behaviour the app relies on

| Behaviour | How BACtwin handles it |
|---|---|
| The event router does not check values (every value is a string) | every check runs in the app before sending ([Checks](06-checks.md)) |
| Relations are checked by an exact lookup of the classes, widened only along `rdfs:subClassOf` | the range of `mont:isAbout` lists every target class explicitly |
| Datatype properties with `rdfs:range` become relations | the TTL declares them without range |
| A node without a `/Name` property is named after its neighbour | `…/BACtwinDataPoint/Name` = BAS |
| The Instance service offers every `Values` pair of every enum item as a choice | one `PropertyEnumItem` per list, `Values = {code: "code - label"}`; the AMEV metadata stays in the catalog |
| `mont:isAbout` is shared with other apps (AASX, IoT) | every `isAbout` query filters by the subject class |
| A batch is visible only once the router applied it | the client refetches when the progress hub reports the graph through |
| FastEndpoints answers `400` to a GET with `Content-Type: application/json` and no body | the client sends the header only with a body |

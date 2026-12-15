# Interfaces

## Reading the graph

- **Use cases**: those assigned to BACtwin in Platform Config, which is the Kafka ACL of the client
  `app-bac-twin`. `Gaeco.Graph.Projection` (group `app-bac-twin.graph`, tables `graph_*`) reads the state
  topics `ekkodale.gaeco.graph.public.<useCaseId>.current` the client may read; `Gaeco.UseCase.Projection`
  (group `app-bac-twin.usecase`, tables `usecase_*`) gives their names. A use case whose topic the client
  no longer sees is hidden: it is neither listed nor served, its rows stay until the use case is deleted.
- **One use case per request**: the client sends it in the header `X-Use-Case`
  (`UseCaseScopeMiddleware` sets the request's `GraphScope`; with exactly one assigned the header is not
  needed). A use case not assigned or hidden answers `409`.
- Every query reads the active nodes and the relations with both ends active in that use case; values
  come from the node's `Values`; the element search runs in SQL over them.
- The IFC files of a building are the nodes `mont#IfcFileResource` with `mont:isAbout` to the building's
  IfcProject, if the use case may read them. BACtwin does not read the files themselves.
- **Progress**: `/hubs/progress` (`ProgressChanged`, streams `graph` and `useCases`; `graph` names the
  assigned use cases in `subjectId`). The client refetches the graph queries once a stream is through,
  and the use cases when `subjectId` changes. No timer, no polling.

## Writing the graph

Inbox `ekkodale.gaeco.graph.inbox.app-bac-twin`, CloudEvents headers (`ce_source=app-bac-twin`), one
change batch (`Mode: Changes`) per Kafka transaction, transactional id `app-bac-twin.writer`. The user's
`sub` is the `Actor`. The batch goes into the use case of the request; `GraphWriter` checks before
sending that it is assigned to BACtwin and answers `409` otherwise.

- **Node id**: UUIDv5 over the complete BAS, namespace `b1c7e2d4-5a6f-5b8c-9d0e-2f3a4b5c6d7e`.
- **Save**: `NodeUpserted` (a new node with all set values, an existing one with the changed values
  only, a cleared field as `null`), then `RelationUpserted` `mont:isAbout` if the link is missing.
  Nothing differs: no batch (`unchanged`).
- **BAS changed**: new node and link, `RelationDeleted` and `NodeDeleted` of the old node in the same
  batch (`replaced`).
- **Remove**: `RelationDeleted`; `NodeDeleted` when the data point has no other link. Both withdraw
  BACtwin's own statement; a node no source knows any more is archived by the event router.
- **Mass import** and taking it back: all rows in one batch.
- **Place gone**: each time the graph of an assigned use case is caught up (`DataPointCleanup`), the
  links of data points whose place is archived are withdrawn the same way.
- Only data point nodes are written; the building objects are never touched.
- **Confirmation**: the save returns the batch id; `GET /api/batches/{batchId}` answers once the
  projection holds its `BatchApplied`. A rejected batch has no `BatchApplied`; its reasons are shown in
  the Event Router.

## REST API

Base `/api`, JWT bearer. Every graph route works in the use case of the header `X-Use-Case`.

| Method | Route | Purpose |
|---|---|---|
| GET | `/usecases` | `{listed, useCases: [{id, name}]}`: the use cases assigned to BACtwin |
| GET | `/buildings` | IBPDI buildings (with `buildingCode`) and IFC buildings |
| GET | `/buildings/{id}/tree` | IFC building → storeys → spaces → elements, `dataPointIds` at every level |
| GET | `/buildings/{id}/datapoints` | every data point of the building with its place |
| GET | `/elements/search?buildingId=&q=` | element search |
| GET | `/catalog` | AMEV selection lists (version, lists, medium/position combinations) |
| GET | `/targets/{id}/datapoints` | form context: parent chain, operator specification, Orts-BAS proposal, data points |
| POST | `/targets/{id}/datapoints/check` | `{input, editedNodeId}` → composed BAS, node id, issues per field |
| POST | `/targets/{id}/datapoints` | save; `422` with `issues` if a check fails (nothing is sent) |
| DELETE | `/targets/{id}/datapoints/{nodeId}` | remove |
| GET | `/datapoints/{nodeId}` | one data point |
| GET | `/specs` | operator specification of the default and of every portfolio |
| PUT | `/specs/{portfolioKey}` | store one (`default` for all portfolios without their own); role `admin` |
| GET | `/me` | `{canEditSpecs}`: whether the user has the role `admin` |
| GET | `/batches/{batchId}` | a batch BACtwin sent, once applied (`404` before, or when rejected) |
| POST | `/buildings/{id}/import` | mass import of an AKS list (multipart: `file`, `deviceInstance`, `instanceStart`, `sourceFromFile`, `placeMap`, `apply`): preview or save |
| GET | `/imports?buildingId=` | the imports into the use case with the data points they created |
| DELETE | `/imports/{id}` | take an import back: removes every data point it created |
| GET | `/status` | graph size, data point count, how far the graph projection has read |

Outside `/api`: `/health` (anonymous), `/hubs/progress` (SignalR, anonymous), `/swagger` in Development.

# Development

Starting the app next to the local platform with `start.bat`: [README](../../README.md#develop-locally).

## Server alone

```bash
docker run -d --name bactwin-dev-appdb -e POSTGRES_USER=bactwin -e POSTGRES_PASSWORD=bactwin -e POSTGRES_DB=bactwin -p 5497:5432 postgres:18
cd Server/Api && dotnet run --launch-profile http        # http://localhost:5670, Swagger /swagger
dotnet test Gaeco.BacTwin.sln                            # from the repository root
```

`appsettings.Development.json` uses the client `app-bac-twin` with its local dev secret, Kafka on
`localhost:9092` and Keycloak on `localhost:9345`. Migrations run at startup; a new one:
`cd Server && dotnet tool restore && dotnet ef migrations add <Name> -p Infrastructure -s Api -o Migrations`.

The `Gaeco.*` packages come from the gaeco feed (`nuget.config`); the Docker build gets it as the
secret `_docker/nuget.config`.

## Client alone

```bash
cd Client
cp .env.example .env       # VITE_API_URL=http://localhost:5670
npm install
npm run dev                # standalone on http://localhost:3170
npm run build && npm run lint && npm test
```

With `VITE_KEYCLOAK_AUTHORITY` empty the standalone app runs without sign-in, against a server started
with `ASPNETCORE_ENVIRONMENT=Development` and `Keycloak__RequireAuthentication=false`.

## Tests and tools

| Path | What |
|---|---|
| `Server/Api.Tests` | xUnit: BAS round trip of every complete key of AMEV library 1 sheet 4.1, every check, the planners, catalog, proposal, tree, events |
| `testdata/` | AMEV library 1 sheet 4.1 (`amev-bibliothek1-blatt-4.1.tsv`), sample data points with negative examples per check (`bactwin-samples.json`) |
| `_docker/demo/` | the demo seed of `start.bat demo` (`seed.py`, `datapoints.json`) |
| `tools/seed-bactwin.py` | `python -I tools/seed-bactwin.py`: gives the group Admin in use case `Demo` Write on the data point and Read on the places |
| `tools/e2e_import.py` | `python -I tools/e2e_import.py <list.xlsx>`: preview, import, re-import and taking back against the local platform |
| `tools/e2e_local.py` | end-to-end walk of the form path against the local platform; parts of it still read the topic `ekkodale.gaeco.graph.public.changes` and `/api/dead-letters`, which no longer exist |
| `tools/BactwinCatalog/`, `tools/MontBactwin/`, `tools/MontBactwinGuideline/` | generators of the catalog, the ontology and the guideline: [../../ontology/README.md](../../ontology/README.md) |

## Troubleshooting

- **A saved data point does not appear**: the batch was rejected. Its reason is in the plugin
  **Event Router**; usually the use case lacks Write on `mont#BACtwinDataPoint` or Read on the place.
- **`409` on every call**: the use case in `X-Use-Case` is not assigned to BACtwin, or the client
  `app-bac-twin` cannot read its topic yet.
- **`403`**: the user's token lacks the client role `user` of `app-bac-twin` (or `admin` for `PUT /specs`).

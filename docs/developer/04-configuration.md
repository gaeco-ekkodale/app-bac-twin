# Configuration

## Identity and labels

All three containers carry the label `app.client: app-bac-twin`; the server also `app.client.kafka` and
`app.client.inbox`. The server reads `KEYCLOAK_CLIENT_ID` and `KEYCLOAK_CLIENT_SECRET`, logs in to Kafka
with SASL/OAUTHBEARER and accepts only user tokens with `app-bac-twin` in `aud` and its client role
`user`. Changing an operator specification needs the client role `admin` (label
`app.client.role.admin`; the group Admin has it); only that role sees the last error of the graph
projection in `/status`. The viewer's classes are in the label `app.mfe.viewer.classifications`.

## Server environment

Set by `_docker/docker-compose.yml`:

| Variable | Default | Note |
|---|---|---|
| `KEYCLOAK_CLIENT_ID`, `KEYCLOAK_CLIENT_SECRET` | – (required) | the client `app-bac-twin`: Kafka login and the audience of user tokens |
| `Kafka__Address` | `gaeco-broker:29092` | from `KAFKA_ADDRESS` |
| `Kafka__TokenEndpoint` | – | `<keycloak>/realms/<realm>/protocol/openid-connect/token` |
| `Keycloak__ServerUrl`, `Keycloak__Realm`, `Keycloak__Authority` | see `appsettings.json` | where the metadata is fetched from, and the issuer accepted; kept apart because the two addresses differ inside Docker |
| `Keycloak__RequireAuthentication` | `true` | `false` lets every endpoint run anonymously (local only) |
| `Database__Host`, `__Port`, `__Name`, `__User`, `__Password` | `bac-twin-postgres`, 5432, `bactwin` | |
| `Graph__*` | `Domain/Graph/GraphVocabulary.cs` | class and relation IRIs, building code property, IFC file reference |

Fixed in code: the inbox `ekkodale.gaeco.graph.inbox.app-bac-twin`, the consumer groups
`app-bac-twin.usecase` and `app-bac-twin.graph`, the transactional id `app-bac-twin.writer` (all
derived from the client id).

## Package variables

`_docker/.env.example`, `.env.schema.yaml`: the image tags `BACTWIN_SERVER_TAG` and
`BACTWIN_CLIENT_TAG`, `BACTWIN_MOUNT_ROUTE` (default `/bactwin`) and `BACTWIN_POSTGRES_PASSWORD`; the
rest are shared platform values (`DOMAIN`, `KAFKA_ADDRESS`, Keycloak).

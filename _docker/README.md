# BACtwin

Links BACnet data points, addressed by the AMEV BACtwin user addressing key (BAS), to buildings,
storeys, spaces and elements of the gaeco graph.

- **App** "BACtwin" in the menu: pick a place, get the location part of the key proposed from the
  graph, choose the function blocks from the AMEV lists, enter the BACnet address. Every field is
  checked; the app writes one node `mont:BACtwinDataPoint` per BACnet object, linked to the place with
  `mont:isAbout`. AKS list exports can be imported and taken back. Admins of the app set the operator
  specification per portfolio.
- **Viewer** "BACnet" in the viewer bar: the data points of the selected building object.
- **Model** under `gaeco/`: `mont-bactwin.ttl` and `mont-bactwin.guideline`, installed with the package.

| Service | Purpose |
|---|---|
| `bac-twin-server` | REST API at `bactwin.api.<DOMAIN>`; reads the graph of its use cases, writes its inbox; client `app-bac-twin` |
| `bac-twin-client` | the App (module `BactwinApp`, route `BACTWIN_MOUNT_ROUTE`, default `/bactwin`) |
| `bac-twin-viewer` | the Viewer (module `BactwinViewer`), same image |
| `bac-twin-postgres` | the app's database |

The shared variables (`DOMAIN`, Keycloak, Kafka) come from the environment; the client secret and the
database password are generated.

After the install an admin assigns use cases to BACtwin (Platform Config) and gives them Read on the
places (IBPDI and IFC buildings, storeys, spaces, elements) and Write on `mont#BACtwinDataPoint`
(Access rights). Changing the operator specification needs the app's role `admin`, which the group
`Admin` has.

Documentation: https://github.com/gaeco-ekkodale/app-bac-twin/tree/main/docs

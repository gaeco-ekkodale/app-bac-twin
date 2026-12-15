# BACtwin for developers

BACtwin is a gaeco app: a .NET server and a React micro frontend (app and viewer) that write BACnet data
points (`mont:BACtwinDataPoint`, addressed by the AMEV BAS) into the gaeco graph and link them to places
with `mont:isAbout`. The platform rules for apps (identity, inbox, reading, rights, UI) are in the
[modules guide](https://github.com/gaeco-ekkodale/gaeco/tree/main/docs/developer/modules).

## Pages

- [Architecture](01-architecture.md): parts, client, the platform behaviour the app relies on
- [Interfaces](02-interfaces.md): reading and writing the graph, REST API, progress hub
- [Data model](03-data-model.md): the ontology model, the operator specification, storage
- [Configuration](04-configuration.md): identity and labels, environment variables, package variables
- [Development](05-development.md): server and client alone, tests, tools, troubleshooting
- [Checks](06-checks.md): every check that runs before a data point is sent
- [Mass import](07-mass-import.md): the AKS list import and taking it back

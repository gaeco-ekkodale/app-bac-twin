# Mass import

Input: the first sheet of an .xlsx AKS list export (EPLAN `Export_AKS_Liste`): `Level{n}_…_Bezeichnung`
for level 2 (information source), 3 Gewerk, 4 Anlage, 5 Teilanlage (`##` = 00), 6 storey, 8 area or
room, 10–15 Baugruppe to Erweiterung, plus `BAC Object Type Short`, `BAC Object Template ID` and
`BAC Description [28] (konfigurierbar)`. Headers are matched loosely; placeholders (`#####`,
`###-##-###`) count as empty. Limits: 10 MB, 5,000 rows, 10 million characters per unpacked part of
the file.

- **Place**: room → `IfcSpace` by name, else storey by name or level (`U02` = -2, `6.OG`), else the IFC
  building; each place of the list can be reassigned (`placeMap`).
- **Orts-BAS**: proposed from the graph as in the form; a block the graph has no value for comes from
  the list (storey and room number, `U02-00-001` → `U20001`); the first free block takes level 2.
- **BACnet address**: the list carries none; the device instance is a parameter, object instances are
  assigned per object type from `instanceStart`, skipping used ones; an existing data point keeps its
  address.
- Every row runs through `DataPointValidator`; duplicates inside the list (BAS, BACnet address) are
  errors; a code without a number (`GS~`) becomes `01` with a warning. Only rows without errors are
  saved, through the normal save path.
- Each applied import is stored (`data_point_import`, `data_point_import_item`); taking it back removes
  the data points it created in that use case; data points that existed before stay.

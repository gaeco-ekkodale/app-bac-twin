# Add a data point

Click **+ Neuer Datenpunkt**. The form has three steps; next to it the BAS grows as you fill it in and
explains each block ("So liest sich der Schlüssel").

1. **Ort** (Orts-BAS): proposed from the graph and the operator specification; each field says where
   its value comes from.
2. **Funktion** (Funktions-BAS): Anlage, Teilanlage, Baugruppe, Medium and Position, Aggregat,
   Betriebsmittel, Funktion and Erweiterung from the AMEV lists, each code with its meaning.
3. **BACnet-Adresse**: object type, device instance, object instance, template and description.

The counter x/64 shows the length of the BACnet object name, the badge below it the state of the
checks. A field with an error turns red and blocks saving (e.g. a mounting place `EG.01`: only letters
and digits); "↺" takes the proposal back. A warning is yellow and allows saving (a code AMEV marks
"nicht mehr verwenden", a medium/position combination AMEV does not list).

Click **Speichern und mit … verknüpfen**. Once the event router has applied the change, a green message
confirms the link; the new card is marked "neu" and the badges in the tree count it. **In der
Viewer-Leiste zeigen** opens the viewer **BACnet** at the place.

## Change or remove

To change a data point, click **Bearbeiten** on its card; to remove it, **Entfernen…** then
**Entfernen**. Confirmations are shown in the page, not as browser dialogs.

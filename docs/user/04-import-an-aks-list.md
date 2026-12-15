# Import an AKS list

In a building, tab **Import**, four steps:

1. Choose an .xlsx AKS list export (EPLAN `Export_AKS_Liste`) or drop it on the page.
2. Set the device instance and the first object instance, then **Liste prüfen**: every row is checked
   like the form; rows with errors are listed with the reason (codes AMEV does not know, duplicate keys,
   missing object type).
3. Places of the list that the model does not have fall back to the storey or the building; reassign
   them to a room or storey.
4. **… Datenpunkte importieren**, then confirm in the page. The import is confirmed in the graph row by
   row, and the badges in the tree count the new data points.

**Import zurücknehmen…** at the bottom removes every data point the import created in one step; data
points that existed before stay.

# Using BACtwin

BACtwin is the menu entry **BACtwin** in the gaeco shell. You link BACnet data points to buildings,
storeys, rooms and elements, check their keys against the AMEV lists, import AKS lists and see the data
points of any building object in the viewer bar. Its labels are in German; they are quoted in these
pages as the app shows them. How to sign in, choose use cases and work in the shell:
[gaeco user guide](https://github.com/gaeco-ekkodale/gaeco/tree/main/docs/user).

You need a use case assigned to BACtwin with Read on the buildings and Write on BACtwin data points.
With the local demo data (`start.bat demo`) the use case `Demo` has sample data points in the demo
building.

## Pages

- [Find a place](01-find-a-place.md): choose a building and a storey, room or element, see its data points
- [Add a data point](02-add-a-data-point.md): the three-step form, checks, saving, editing and removing
- [In the viewer bar](03-viewer-bar.md): the viewer **BACnet** next to every other app
- [Import an AKS list](04-import-an-aks-list.md): many data points from an EPLAN export, and taking an import back
- [Operator specification](05-operator-specification.md): the key format per portfolio (admins)
- [Narrow screens](06-narrow-screens.md): the layout below 768 px

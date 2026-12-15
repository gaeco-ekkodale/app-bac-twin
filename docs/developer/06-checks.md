# Checks

All checks run in the app before anything is sent; the event router does not check values.

Syntax per block, value in the AMEV list, AMEV status "nicht mehr verwenden" (warning), number ranges
(01–99, 00–99, 1–9), medium and position (fixed codes take no position; combinations AMEV does not list
are a warning), Orts-BAS against the operator specification (blocks, length, characters, required),
Orts-BAS against the building code of the place (warning), total length ≤ 64, BAS unique, BACnet address
unique, BACnet ranges 0–4194302, extension and object type (`TL`→TL, `EE`→EE, `ZP`→SCH), template and
object type, description and endpoint ≤ 255 characters.

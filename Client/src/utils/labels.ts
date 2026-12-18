// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

import type { CatalogEntry, UseCase } from '../types'

// German names of the IFC classes a data point hangs at: the spatial levels and the elements of the
// technical building equipment. Keys are the class names without "Ifc".
const IFC_NAMES: Record<string, string> = {
  Building: 'Gebäude',
  BuildingStorey: 'Geschoss',
  Space: 'Raum',
  Site: 'Grundstück',
  Actuator: 'Stellantrieb',
  AirTerminal: 'Luftauslass',
  AirTerminalBox: 'Volumenstromregler',
  AirToAirHeatRecovery: 'Wärmerückgewinnung',
  Alarm: 'Melder',
  Beam: 'Träger',
  Boiler: 'Kessel',
  BuildingElementProxy: 'Sonstiges Bauteil',
  Chiller: 'Kältemaschine',
  Coil: 'Register',
  Column: 'Stütze',
  Compressor: 'Verdichter',
  Controller: 'Regler',
  CooledBeam: 'Kühlbalken',
  CoolingTower: 'Kühlturm',
  Covering: 'Bekleidung',
  CurtainWall: 'Vorhangfassade',
  Damper: 'Klappe',
  DistributionBoard: 'Verteiler',
  DistributionControlElement: 'GA-Element',
  Door: 'Tür',
  DuctSilencer: 'Schalldämpfer',
  ElectricAppliance: 'Elektrogerät',
  Element: 'Bauteil',
  Fan: 'Ventilator',
  Filter: 'Filter',
  FireSuppressionTerminal: 'Löschanlage',
  FlowInstrument: 'Anzeigeinstrument',
  FlowMeter: 'Zähler',
  FurnishingElement: 'Einrichtung',
  Furniture: 'Möbel',
  HeatExchanger: 'Wärmetauscher',
  Humidifier: 'Befeuchter',
  Lamp: 'Lampe',
  LightFixture: 'Leuchte',
  Outlet: 'Steckdose',
  Pump: 'Pumpe',
  Railing: 'Geländer',
  Roof: 'Dach',
  SanitaryTerminal: 'Sanitärobjekt',
  Sensor: 'Sensor',
  ShadingDevice: 'Sonnenschutz',
  Slab: 'Decke',
  SpaceHeater: 'Heizkörper',
  Stair: 'Treppe',
  SwitchingDevice: 'Schalter',
  Tank: 'Behälter',
  TransportElement: 'Aufzug',
  UnitaryControlElement: 'Bediengerät',
  UnitaryEquipment: 'Lüftungs- und Klimagerät',
  UnitaryEquipmentAIRHANDLER: 'Lüftungsgerät',
  Valve: 'Ventil',
  Wall: 'Wand',
  WallStandardCase: 'Wand',
  Window: 'Fenster',
}

/** The class name of an IRI or a local name: ".../class/IfcDoor" -> "IfcDoor". */
const localName = (classification: string | null | undefined) => (classification ?? '').split(/[/#]/).pop() ?? ''

/** German class name for people: "IfcSpace" -> "Raum", "IfcDoor" -> "Tür"; unknown classes without "Ifc". */
export function className(classification: string | null | undefined): string {
  const local = localName(classification)
  // IFC class names are short; the cap keeps the suffix regex below linear in practice.
  if (!local.startsWith('Ifc') || local.length > 80) return local
  const base = local.slice(3)
  // Predefined types carry their enum value as an upper-case suffix: IfcDoorGATE -> Door.
  return IFC_NAMES[base] ?? IFC_NAMES[base.replace(/[A-Z_]{2,}$/, '')] ?? base
}

/**
 * Readable element name. Authoring tools export "Family:Type:ElementId", e.g.
 * "Lüftungsgerät:RLT 1:2449829" -> "Lüftungsgerät · RLT 1": the numeric id goes.
 */
export function elementName(name: string | null | undefined): string {
  if (!name) return ''
  const parts = name.split(':').map((p) => p.trim()).filter(Boolean)
  if (parts.length > 1 && /^\d+$/.test(parts[parts.length - 1])) parts.pop()
  const unique = parts.filter((p, i) => i === 0 || p !== parts[i - 1])
  return unique.join(' · ') || name
}

/** How a building object is called in headings: "Raum 1", "Level 0", "Lüftungsgerät · RLT 1". */
export function placeName(classification: string | null | undefined, name: string | null | undefined): string {
  const kind = className(classification)
  const local = localName(classification)
  if (!name?.trim()) return kind
  if (local === 'IfcSpace') return /^raum\b/i.test(name) ? name : `Raum ${name}`
  if (local === 'IfcBuildingStorey') return /^\d/.test(name) ? `Geschoss ${name}` : name
  if (local === 'IfcBuilding') return name
  return elementName(name)
}

/** An AMEV text without its trailing remarks in brackets: "Raum (Schalenmodell)" -> "Raum". */
export function shortText(text: string | null | undefined): string {
  let result = (text ?? '').trim()
  for (;;) {
    const next = result.replace(/\s*\([^()]*\)$/, '').trim()
    if (next === result || !next) return result
    result = next
  }
}

/** The short German meaning of a catalog entry, else its code. */
export const meaningOf = (entry: CatalogEntry | undefined, code: string) => shortText(entry?.de) || code

// BACnet object types of the AMEV profiles AS-C/AS-D (the catalog brings the codes only).
const OBJECT_TYPES: Record<string, string> = {
  AI: 'Analogeingang',
  AO: 'Analogausgang',
  AV: 'Analogwert',
  BI: 'Binäreingang',
  BO: 'Binärausgang',
  BV: 'Binärwert',
  CAL: 'Kalender',
  DEV: 'Gerät (Device)',
  EE: 'Ereignisüberwachung',
  LP: 'Regelkreis',
  MI: 'Mehrstufiger Eingang',
  MO: 'Mehrstufiger Ausgang',
  MV: 'Mehrstufiger Wert',
  NC: 'Meldeklasse',
  SCH: 'Zeitplan',
  SV: 'Strukturansicht',
  TL: 'Datenaufzeichnung',
}

/** "AI" -> "Analogeingang"; unknown types as they are. */
export const objectTypeName = (code: string | null | undefined) => (code ? (OBJECT_TYPES[code] ?? code) : '')

/** "AI – Analogeingang", for the selection list. */
export const objectTypeLabel = (code: string) => (OBJECT_TYPES[code] ? `${code} – ${OBJECT_TYPES[code]}` : code)

/** A BACnet address as the form (numbers) or the building list (strings) brings it. */
type Address = { objectType: string | null; objectInstance: number | string | null; deviceInstance: number | string | null }

/** The BACnet address in words: "Analogeingang 4 · Automationsstation 1001". */
export function bacnetAddress(address: Address): string {
  const object = `${objectTypeName(address.objectType) || 'Objekt'} ${address.objectInstance ?? '?'}`
  return address.deviceInstance === null ? object : `${object} · Automationsstation ${address.deviceInstance}`
}

/** The BACnet address as engineers write it: "AI:4 @ Device 1001". */
export const bacnetAddressShort = (address: Address) =>
  `${address.objectType ?? '?'}:${address.objectInstance ?? '?'} @ Device ${address.deviceInstance ?? '?'}`

/** "1 Datenpunkt", "3 Datenpunkte". */
export const dataPointCount = (n: number) => `${n} Datenpunkt${n === 1 ? '' : 'e'}`

/** A use case by its name, by its id while the service does not know the name yet. */
export const nameOfUseCase = (u: UseCase) => u.name ?? u.id

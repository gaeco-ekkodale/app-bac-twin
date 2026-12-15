// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

import type { BuildingTree, Catalog, CatalogEntry, DataPointInput, Issue, OrtsSuggestion, Target, TreeElement } from '../types'

export const DEPRECATED = 'nicht mehr verwenden'

/** The entries of one selection list of the catalog (key = property local name, e.g. bactwinFunktion). */
export function list(catalog: Catalog | undefined, key: string): CatalogEntry[] {
  return catalog?.lists.find((l) => l.key === key)?.items ?? []
}

/** "MW~ – Messwert", with the AMEV status appended. */
export function entryLabel(entry: CatalogEntry): string {
  const status = entry.status ? ` (${entry.status})` : ''
  return entry.de ? `${entry.code} – ${entry.de}${status}` : `${entry.code}${status}`
}

/** The positions AMEV lists for a medium (Values listedPositions). */
export function listedPositions(catalog: Catalog | undefined, medium: string | null): string[] {
  if (!medium) return []
  return list(catalog, 'bactwinMedium').find((m) => m.code === medium)?.values.listedPositions?.split(',') ?? []
}

export function mediumKind(catalog: Catalog | undefined, medium: string | null): string | undefined {
  if (!medium) return undefined
  return list(catalog, 'bactwinMedium').find((m) => m.code === medium)?.values.kind
}

export const issuesFor = (issues: Issue[] | undefined, field: string) => (issues ?? []).filter((i) => i.field === field)

export function emptyInput(blocks: number): DataPointInput {
  return {
    ortsBlocks: Array.from({ length: blocks }, () => null),
    gewerk: null,
    anlage: null,
    anlageNr: null,
    teilanlageNr: null,
    baugruppe: null,
    baugruppeNr: null,
    medium: null,
    position: null,
    aggregat: null,
    aggregatNr: null,
    betriebsmittel: null,
    betriebsmittelNr: null,
    funktion: null,
    funktionNr: null,
    erweiterung: null,
    objectType: null,
    deviceInstance: null,
    objectInstance: null,
    objectTemplate: null,
    description: null,
    endpoint: null,
  }
}

/** A new data point: Orts-BAS from the proposal, trade 480 (building automation), whole plant 00. */
export function newInput(suggestions: OrtsSuggestion[], teilanlagen: boolean): DataPointInput {
  return {
    ...emptyInput(suggestions.length),
    ortsBlocks: suggestions.map((s) => s.value),
    gewerk: '480',
    teilanlageNr: teilanlagen ? 0 : null,
  }
}

const IFC_CLASS = 'https://identifier.buildingsmart.org/uri/buildingsmart/ifc/4.3/class/'

/** Every object of the tree a data point can hang at, by id. */
export function targetsOf(tree: BuildingTree | undefined): Map<string, Target & { dataPointIds: string[] }> {
  const map = new Map<string, Target & { dataPointIds: string[] }>()
  if (!tree) return map
  for (const b of tree.ifcBuildings)
    map.set(b.id, { id: b.id, name: b.name, kind: 'Gebäude', classification: 'IfcBuilding', classificationIdentifier: IFC_CLASS + 'IfcBuilding', dataPointIds: b.dataPointIds })
  for (const s of tree.storeys) {
    map.set(s.id, { id: s.id, name: s.name, kind: 'Geschoss', classification: 'IfcBuildingStorey', classificationIdentifier: IFC_CLASS + 'IfcBuildingStorey', dataPointIds: s.dataPointIds })
    for (const sp of s.spaces) {
      map.set(sp.id, { id: sp.id, name: sp.name, kind: 'Raum', classification: 'IfcSpace', classificationIdentifier: IFC_CLASS + 'IfcSpace', dataPointIds: sp.dataPointIds })
      for (const e of sp.elements) map.set(e.id, element(e))
    }
    for (const e of s.elements) map.set(e.id, element(e))
  }
  return map
}

const element = (e: TreeElement): Target & { dataPointIds: string[] } => ({
  id: e.id,
  name: e.name,
  kind: 'Bauteil',
  classification: e.classification,
  classificationIdentifier: e.classificationIdentifier,
  dataPointIds: e.dataPointIds,
})

export function countDataPoints(tree: BuildingTree | undefined): number {
  let n = 0
  for (const t of targetsOf(tree).values()) n += t.dataPointIds.length
  return n
}

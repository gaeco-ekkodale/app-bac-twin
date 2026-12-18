// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

import { describe, expect, it } from 'vitest'
import type { BuildingTree, Catalog } from '../types'
import { countDataPoints, entryLabel, issuesFor, listedPositions, newInput, targetsOf } from './catalog'

const catalog: Catalog = {
  version: 'BACtwin 2026 AMEV1.2',
  combinations: [],
  lists: [
    {
      key: 'bactwinMedium',
      iri: 'x',
      name: 'BAS 4 Medium',
      items: [{ code: 'HZ', de: 'Heizung', en: null, status: null, amevUuid: null, values: { kind: 'medium', listedPositions: 'I,R,V,X' } }],
    },
  ],
}

const tree: BuildingTree = {
  id: 'b',
  name: 'Musterhaus',
  classificationIdentifier: 'ibpdi',
  dataPointIds: [],
  ifcBuildings: [{ id: 'ifc', name: 'Musterhaus', ifcGlobalId: null, dataPointIds: ['d1'] }],
  storeys: [
    {
      id: 's0',
      name: 'Level 0',
      ifcGlobalId: null,
      dataPointIds: [],
      spaces: [{ id: 'r1', name: '1', ifcGlobalId: null, dataPointIds: ['d2', 'd3'], elements: [] }],
      elements: [{ id: 'door', name: 'Tür', classificationIdentifier: 'x', classification: 'IfcDoor', ifcGlobalId: null, dataPointIds: ['d4'] }],
    },
  ],
}

describe('catalog helpers', () => {
  it('labels an entry with its status', () => {
    expect(entryLabel({ code: 'GBG', de: 'Gebäude', en: null, status: 'nicht mehr verwenden', amevUuid: null, values: {} })).toBe(
      'GBG – Gebäude (nicht mehr verwenden)',
    )
  })

  it('reads the listed positions of a medium', () => {
    expect(listedPositions(catalog, 'HZ')).toEqual(['I', 'R', 'V', 'X'])
    expect(listedPositions(catalog, null)).toEqual([])
  })

  it('prefills a new data point from the Orts-BAS proposal', () => {
    const input = newInput([{ label: 'Gebäude-ID', source: 'x', value: '1' }, { label: 'Montageort', source: null, value: null }], true)
    expect(input.ortsBlocks).toEqual(['1', null])
    expect(input.gewerk).toBe('480')
    expect(input.teilanlageNr).toBe(0)
  })

  it('collects every target of the tree', () => {
    const targets = targetsOf(tree)
    expect([...targets.keys()]).toEqual(['ifc', 's0', 'r1', 'door'])
    expect(targets.get('r1')?.kind).toBe('Raum')
    expect(countDataPoints(tree)).toBe(4)
  })

  it('filters issues by field', () => {
    expect(issuesFor([{ field: 'gewerk', severity: 'Error', code: 'required', message: 'm' }], 'anlage')).toEqual([])
  })
})

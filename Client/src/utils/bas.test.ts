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
import type { Catalog, CatalogEntry, DataPointInput, OrtsBlock } from '../types'
import { basInWords, dataPointTitle, explainBas, functionPart } from './bas'
import { emptyInput } from './catalog'

const entry = (code: string, de: string, values: Record<string, string> = {}, status: string | null = null): CatalogEntry => ({
  code,
  de,
  en: null,
  status,
  amevUuid: null,
  values,
})

const catalog: Catalog = {
  version: 'BACtwin 2026 AMEV1.2',
  combinations: [],
  lists: [
    { key: 'bactwinGewerk', iri: 'x', name: 'Gewerk', items: [entry('480', 'Gebäudeautomationssystem'), entry('430', 'Lufttechnische Anlagen')] },
    { key: 'bactwinAnlage', iri: 'x', name: 'Anlage', items: [entry('RAR', 'Raum (Schalenmodell)'), entry('LTA', 'Lüftungsanlage')] },
    { key: 'bactwinBaugruppe', iri: 'x', name: 'Baugruppe', items: [entry('TME', 'Temperierungseinheit (Heiz- und Kühl-Register)'), entry('GBG', 'Gruppierung Baugruppenebene', {}, 'nicht mehr verwenden')] },
    {
      key: 'bactwinMedium',
      iri: 'x',
      name: 'Medium',
      items: [entry('RU', 'Raum', { kind: 'medium', listedPositions: 'B,D,W' }), entry('ZU', 'Zuluft', { kind: 'medium' }), entry('DOP', 'Doppelboden', { kind: 'fixed' })],
    },
    { key: 'bactwinPosition', iri: 'x', name: 'Position', items: [entry('~', 'keine Position'), entry('V', 'Vorlauf')] },
    { key: 'bactwinAggregat', iri: 'x', name: 'Aggregat', items: [entry('RBG', 'Raumbediengerät'), entry('VER', 'Ventilator')] },
    { key: 'bactwinBetriebsmittel', iri: 'x', name: 'Betriebsmittel', items: [entry('T~~', 'Temperatur'), entry('MOT', 'Motor')] },
    { key: 'bactwinFunktion', iri: 'x', name: 'Funktion', items: [entry('MW~', 'Messwert'), entry('BM~', 'Betriebsmeldung')] },
    { key: 'bactwinErweiterung', iri: 'x', name: 'Erweiterung', items: [entry('TL', 'referenzierte Datenaufzeichnung')] },
  ],
}

const ortsBlocks: OrtsBlock[] = [
  { label: 'Gebäude-ID', maxLength: 6, fixedLength: false, characters: 'A-Za-z0-9', required: true, source: 'BuildingCode', default: null },
  { label: 'Montageort', maxLength: 6, fixedLength: false, characters: 'A-Za-z0-9', required: true, source: 'StoreySpace', default: null },
  { label: 'Informationsquelle', maxLength: 5, fixedLength: false, characters: 'A-Za-z0-9', required: true, source: 'Free', default: 'R0001' },
]

// The AMEV example of testdata/bactwin-samples.json: room temperature in room 1 of the ekkodale Headquarter.
const roomTemperature: DataPointInput = {
  ...emptyInput(3),
  ortsBlocks: ['1', '000001', 'R0001'],
  gewerk: '480',
  anlage: 'RAR',
  anlageNr: 4,
  teilanlageNr: 1,
  baugruppe: 'TME',
  baugruppeNr: 1,
  medium: 'RU',
  position: '~',
  aggregat: 'RBG',
  aggregatNr: 1,
  betriebsmittel: 'T~~',
  betriebsmittelNr: 1,
  funktion: 'MW~',
  funktionNr: 1,
  objectType: 'AI',
  deviceInstance: 1001,
  objectInstance: 1,
  description: 'Raumtemperatur Raum 1',
}
const ROOM_FUNKTIONS_BAS = '480_RAR04°01_TME01_RU~_RBG01_T~~01_MW~01'

describe('explainBas', () => {
  it('names every block of the AMEV example with its meaning', () => {
    const parts = explainBas({ input: roomTemperature, catalog, funktionsBas: ROOM_FUNKTIONS_BAS, ortsBlocks })
    expect(parts.map((p) => [p.text, p.label, p.meaning])).toEqual([
      ['1', 'Gebäude-ID', ''],
      ['000001', 'Montageort', ''],
      ['R0001', 'Informationsquelle', ''],
      ['480', 'Gewerk', 'Gebäudeautomationssystem'],
      ['RAR04°01', 'Anlage', 'Raum 4, Teilanlage 1'],
      ['TME01', 'Baugruppe', 'Temperierungseinheit 1'],
      ['RU~', 'Medium / Position', 'Raum'],
      ['RBG01', 'Aggregat', 'Raumbediengerät 1'],
      ['T~~01', 'Betriebsmittel', 'Temperatur 1'],
      ['MW~01', 'BM-Funktion', 'Messwert 1'],
    ])
    expect(parts.find((p) => p.key === 'baugruppe')?.description).toBe('Temperierungseinheit (Heiz- und Kühl-Register)')
  })

  it('composes the blocks like the service when its BAS is not there yet', () => {
    const composed = explainBas({ input: roomTemperature, catalog, ortsBlocks })
    const split = explainBas({ input: roomTemperature, catalog, funktionsBas: ROOM_FUNKTIONS_BAS, ortsBlocks })
    expect(composed.map((p) => p.text)).toEqual(split.map((p) => p.text))
  })

  it('explains a ventilation data point: plant 1 as a whole, unused blocks, the extension', () => {
    const input: DataPointInput = {
      ...emptyInput(0),
      gewerk: '430',
      anlage: 'LTA',
      anlageNr: 1,
      teilanlageNr: 0,
      medium: 'ZU',
      position: 'V',
      aggregat: 'VER',
      aggregatNr: 1,
      betriebsmittel: 'MOT',
      betriebsmittelNr: 1,
      funktion: 'BM~',
      funktionNr: 1,
      erweiterung: 'TL',
    }
    const parts = explainBas({ input, catalog, funktionsBas: '430_LTA01°00_#####_ZUV_VER01_MOT01_BM~01_TL' })
    expect(parts.map((p) => [p.text, p.meaning, p.unused])).toEqual([
      ['430', 'Lufttechnische Anlagen', false],
      ['LTA01°00', 'Lüftungsanlage 1, Gesamtanlage', false],
      ['#####', '', true],
      ['ZUV', 'Zuluft, Vorlauf', false],
      ['VER01', 'Ventilator 1', false],
      ['MOT01', 'Motor 1', false],
      ['BM~01', 'Betriebsmeldung 1', false],
      ['TL', 'referenzierte Datenaufzeichnung', false],
    ])
    expect(basInWords(parts)).toBe('Lüftungsanlage 1, Gesamtanlage · Zuluft, Vorlauf · Ventilator 1 · Motor 1 · Betriebsmeldung 1 · referenzierte Datenaufzeichnung')
  })

  it('says where an Orts-BAS block came from, and marks what the user changed or left empty', () => {
    const suggestions = [
      { label: 'Gebäude-ID', source: 'Gebäude-Code: 1', value: '1' },
      { label: 'Montageort', source: 'Geschoss + Raum: Ebene 0 / 1', value: '000001' },
      { label: 'Informationsquelle', source: null, value: 'R0001' },
    ]
    const input = { ...roomTemperature, ortsBlocks: ['1', 'EG01', null] }
    const orts = explainBas({ input, catalog, ortsBlocks, suggestions, markAdjusted: true }).filter((p) => p.group === 'orts')
    expect(orts.map((p) => [p.text, p.meaning, p.unused, p.fields])).toEqual([
      ['1', 'Gebäude-Code: 1', false, ['ortsBlocks.0']],
      ['EG01', 'angepasst', false, ['ortsBlocks.1']],
      ['—', 'leer', true, ['ortsBlocks.2']],
    ])
    expect(explainBas({ input: roomTemperature, catalog, ortsBlocks, suggestions })[2].meaning).toBe('Vorgabewert des Betreibers')
  })

  it('names Orts-BAS blocks by position without a specification and skips empty ones', () => {
    const input = { ...roomTemperature, ortsBlocks: ['1', null, 'R0001'] }
    const orts = explainBas({ input, catalog }).filter((p) => p.group === 'orts')
    expect(orts.map((p) => [p.label, p.text])).toEqual([
      ['Ort 1', '1'],
      ['Ort 3', 'R0001'],
    ])
  })
})

describe('data point helpers', () => {
  it('names a data point by its description, else by what it does', () => {
    expect(dataPointTitle(roomTemperature, catalog)).toBe('Raumtemperatur Raum 1')
    expect(dataPointTitle({ ...roomTemperature, description: '  ' }, catalog)).toBe('Messwert Temperatur – Raumbediengerät')
    expect(dataPointTitle(emptyInput(0), catalog)).toBe('BACnet-Datenpunkt')
  })

  it('takes the function part off a stored BAS', () => {
    expect(functionPart(`1_000001_R0001_${ROOM_FUNKTIONS_BAS}`, '1_000001_R0001')).toEqual({ funktionsBas: ROOM_FUNKTIONS_BAS, separator: '_' })
    expect(functionPart('A-B-480', 'A-B')).toEqual({ funktionsBas: '480', separator: '-' })
    expect(functionPart(ROOM_FUNKTIONS_BAS, null)).toEqual({ funktionsBas: ROOM_FUNKTIONS_BAS, separator: '_' })
    expect(functionPart(null, null)).toEqual({ funktionsBas: '', separator: '_' })
  })
})

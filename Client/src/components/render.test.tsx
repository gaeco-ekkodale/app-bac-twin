// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { renderToStaticMarkup } from 'react-dom/server'
import { describe, expect, it } from 'vitest'
import { UseCaseContext } from '../shared/useCase'
import type { Catalog, CatalogEntry, DataPointContext, DataPointView, OperatorSpecification } from '../types'
import { emptyInput } from '../utils/catalog'
import { DataPointCard } from './DataPointCard'
import { DataPointForm } from './DataPointForm'
import { TargetPanel } from './TargetPanel'

// Smoke tests of what the visitor sees, rendered to HTML: content first, internals only in the details.

const entry = (code: string, de: string, values: Record<string, string> = {}): CatalogEntry => ({ code, de, en: null, status: null, amevUuid: null, values })

const catalog: Catalog = {
  version: 'BACtwin 2026 AMEV1.2',
  combinations: [],
  lists: [
    { key: 'bactwinGewerk', iri: 'x', name: 'Gewerk', items: [entry('480', 'Gebäudeautomationssystem')] },
    { key: 'bactwinAnlage', iri: 'x', name: 'Anlage', items: [entry('RAR', 'Raum (Schalenmodell)')] },
    { key: 'bactwinMedium', iri: 'x', name: 'Medium', items: [entry('RU', 'Raum', { kind: 'medium' })] },
    { key: 'bactwinAggregat', iri: 'x', name: 'Aggregat', items: [entry('RBG', 'Raumbediengerät')] },
    { key: 'bactwinBetriebsmittel', iri: 'x', name: 'Betriebsmittel', items: [entry('T~~', 'Temperatur')] },
    { key: 'bactwinFunktion', iri: 'x', name: 'Funktion', items: [entry('MW~', 'Messwert')] },
    { key: 'bactwinObjectTemplate', iri: 'x', name: 'Template', items: [entry('AI_MW_T_L_RU_AMEV1', 'Fühler Temperatur Lüftung Raum', { objectType: 'AI' })] },
  ],
}

const spec: OperatorSpecification = {
  portfolioKey: 'default',
  name: 'AMEV-Beispiel (Bibliothek 1, Blatt 4.1)',
  ortsBlocks: [
    { label: 'Gebäude-ID', maxLength: 6, fixedLength: false, characters: 'A-Za-z0-9', required: true, source: 'BuildingCode', default: null },
    { label: 'Montageort', maxLength: 6, fixedLength: false, characters: 'A-Za-z0-9', required: true, source: 'StoreySpace', default: null },
    { label: 'Informationsquelle', maxLength: 5, fixedLength: false, characters: 'A-Za-z0-9', required: true, source: 'Free', default: 'R0001' },
  ],
  separator: '_',
  maxOrtsLength: 23,
  gewerkFormat: 'Numeric',
  teilanlagen: true,
  extensionVariant: 'Separate',
  functionNumberDigits: 2,
  maxTotalLength: 64,
}

const dataPoint: DataPointView = {
  nodeId: '6f1c2d3e-0000-5000-8000-000000000001',
  bas: '1_000001_R0001_480_RAR04°01_#####_RU~_RBG01_T~~01_MW~01',
  ortsBas: '1_000001_R0001',
  targetIds: ['space-1'],
  version: 'BACtwin 2026 AMEV1.2',
  input: {
    ...emptyInput(3),
    ortsBlocks: ['1', '000001', 'R0001'],
    gewerk: '480',
    anlage: 'RAR',
    anlageNr: 4,
    teilanlageNr: 1,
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
    objectTemplate: 'AI_MW_T_L_RU_AMEV1',
    description: 'Raumtemperatur Raum 1',
  },
}

const node = (id: string, classification: string, name: string) => ({ id, classificationIdentifier: `ifc/${classification}`, classification, name })

const context = (dataPoints: DataPointView[]): DataPointContext => ({
  location: {
    target: node('space-1', 'IfcSpace', '1'),
    portfolio: null,
    portfolioName: 'ekkodale',
    building: node('b-1', 'Building', 'ekkodale Headquarter'),
    buildingCode: '1',
    ifcBuilding: node('ifc-1', 'IfcBuilding', 'HQ'),
    storey: node('s-0', 'IfcBuildingStorey', 'Ebene 0'),
    space: node('space-1', 'IfcSpace', '1'),
    element: null,
    portfolioKey: 'default',
  },
  specification: spec,
  ortsSuggestions: [
    { label: 'Gebäude-ID', source: 'Gebäude-Code: 1', value: '1' },
    { label: 'Montageort', source: 'Geschoss + Raum: Ebene 0 / 1', value: '000001' },
    { label: 'Informationsquelle', source: null, value: 'R0001' },
  ],
  dataPoints,
})

const USE_CASE = 'uc-1'

function renderPanel(data: DataPointContext) {
  const client = new QueryClient()
  client.setQueryData(['context', 'space-1', USE_CASE], data)
  return renderToStaticMarkup(
    <QueryClientProvider client={client}>
      <UseCaseContext.Provider value={USE_CASE}>
        <TargetPanel targetId="space-1" buildingId="b-1" catalog={catalog} />
      </UseCaseContext.Provider>
    </QueryClientProvider>,
  )
}

/** The text a visitor reads outside the closed "Technische Details". */
const visibleText = (html: string) =>
  html
    .replace(/<details[\s\S]*?<\/details>/g, '')
    .replace(/<[^>]+>/g, ' ')
    .replace(/\s+/g, ' ')

describe('what the visitor sees', () => {
  it('shows a room with its data points, readable, internals behind the details', () => {
    const html = renderPanel(context([dataPoint]))
    const text = visibleText(html)
    expect(text).toContain('Raum 1')
    expect(text).toContain('ekkodale · ekkodale Headquarter (Gebäude-Code 1) · Ebene 0')
    expect(text).toContain('Raumtemperatur Raum 1')
    expect(text).toContain('Analogeingang 1 · Automationsstation 1001')
    expect(text).toContain('Raum 4, Teilanlage 1 · Raum · Raumbediengerät 1 · Temperatur 1 · Messwert 1')
    expect(text).toContain('+ Neuer Datenpunkt')
    expect(text).not.toContain(dataPoint.nodeId)
    expect(text).not.toContain('IfcSpace')
    expect(html).toContain('Technische Details')
  })

  it('invites to the first data point at an empty room', () => {
    const text = visibleText(renderPanel(context([])))
    expect(text).toContain('Mit Raum 1 ist noch kein Datenpunkt verknüpft.')
    expect(text).toContain('+ Ersten Datenpunkt anlegen')
    expect(text).not.toContain('+ Neuer Datenpunkt')
  })

  it('builds the key step by step in the form and explains a failed check', () => {
    const input = { ...dataPoint.input, ortsBlocks: ['1', 'EG.01', 'R0001'] }
    const client = new QueryClient()
    client.setQueryData(['check', 'space-1', null, input, USE_CASE], {
      input,
      result: {
        bas: { ortsBas: '1_EG.01_R0001', funktionsBas: '480_RAR04°01_#####_RU~_RBG01_T~~01_MW~01', bas: '1_EG.01_R0001_480_RAR04°01_#####_RU~_RBG01_T~~01_MW~01' },
        nodeId: 'n-1',
        issues: [{ field: 'ortsBlocks.1', severity: 'Error', code: 'characters', message: 'Montageort enthält unzulässige Zeichen (erlaubt: A-Za-z0-9).' }],
        hasErrors: true,
      },
    })
    const html = renderToStaticMarkup(
      <QueryClientProvider client={client}>
        <UseCaseContext.Provider value={USE_CASE}>
          <DataPointForm targetId="space-1" context={context([])} catalog={catalog} initial={input} editedNodeId={null} onSaved={() => {}} onCancel={() => {}} />
        </UseCaseContext.Provider>
      </QueryClientProvider>,
    )
    const text = visibleText(html)
    expect(text).toContain('Benutzeradressierungsschlüssel (BAS)')
    expect(text).toContain('So liest sich der Schlüssel')
    expect(text).toContain('EG.01 angepasst Montageort · ✖ prüfen')
    expect(text).toContain('1 Gebäude-Code: 1 Gebäude-ID')
    expect(text).toContain('RBG01 Raumbediengerät 1 Aggregat')
    expect(text).toContain('z. B. 000001 statt EG.01')
    expect(text).toContain('✖ 1 Fehler – Speichern gesperrt')
    expect(html).toMatch(/<button type="submit" disabled="" [^>]*>Speichern und mit Raum 1 verknüpfen<\/button>/)
  })

  it('explains the key of a data point in the viewer', () => {
    const text = visibleText(renderToStaticMarkup(<DataPointCard dataPoint={dataPoint} catalog={catalog} spec={spec} />))
    expect(text).toContain('Raumtemperatur Raum 1')
    expect(text).toContain('Vorlage: Fühler Temperatur Lüftung Raum')
    expect(text).toContain('RAR04°01 Raum 4, Teilanlage 1 Anlage')
    expect(text).toContain('##### nicht belegt Baugruppe')
    expect(text).toContain('000001 Montageort')
    expect(text).not.toContain(dataPoint.nodeId)
  })
})

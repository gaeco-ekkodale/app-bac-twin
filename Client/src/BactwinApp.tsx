// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

import { useEffect, useState } from 'react'
import { Route, Routes, useSearchParams } from 'react-router-dom'
import { useQuery } from '@tanstack/react-query'
import { getBuildingTree, getCatalog, getUseCases } from './api/bactwin'
import { BuildingPicker } from './components/BuildingPicker'
import { ImportView } from './components/ImportView'
import { BactwinProgressSnackbar } from './features/progress/BactwinProgressSnackbar'
import { BuildingDataPointList, SearchResults } from './components/Lists'
import { SpecEditor } from './components/SpecEditor'
import { StructureTree } from './components/StructureTree'
import { TargetPanel } from './components/TargetPanel'
import { UseCasePicker } from './components/UseCasePicker'
import { PluginShell } from './shared/PluginShell'
import { ErrorBox, Hint, Spinner } from './shared/ui'
import { UseCaseContext } from './shared/useCase'
import type { PluginProps, Selection } from './types/plugin'
import { countDataPoints, targetsOf } from './utils/catalog'
import { dataPointCount, nameOfUseCase } from './utils/labels'
import './index.css'

type View = 'datapoints' | 'import' | 'spec'
type LeftTab = 'tree' | 'list'

const LAST_USE_CASE_KEY = 'bactwin.lastUseCase'
const lastBuildingKey = (useCase: string) => `bactwin.lastBuilding.${useCase}`

function readStored(key: string): string | null {
  try {
    return window.localStorage.getItem(key)
  } catch {
    return null
  }
}

function store(key: string, value: string | null) {
  try {
    if (value) window.localStorage.setItem(key, value)
    else window.localStorage.removeItem(key)
  } catch {
    // storage blocked - nothing to remember
  }
}

const DATA_POINT = 'https://gaeco.ekkodale.com/ontology/mont#BACtwinDataPoint'

type Select = (selection: Selection | null, options?: { showViewers?: boolean }) => void

/**
 * Menu entry "BACtwin" - exposed via module federation as ./BactwinApp, mounted by the host under
 * /bactwin. Header: the use case (one of those assigned to BACtwin; preselected when only one is) and the
 * building. Left: search and the structure (or the building's data points); right: the selected building
 * object with its data points and the edit form. Further views: the operator specification and the mass
 * import of an AKS list. Use case and building are kept in the query (?useCase=, ?building=); the selected
 * object is the host's selection, so the viewers next to the app follow it.
 */
function BactwinPage({ selection, select }: { selection: Selection | null; select?: Select }) {
  const [params, setParams] = useSearchParams()
  const useCases = useQuery({ queryKey: ['useCases'], queryFn: getUseCases })
  const assigned = useCases.data?.useCases ?? []
  const requestedUseCase = params.get('useCase') ?? readStored(LAST_USE_CASE_KEY)
  const useCase = assigned.find((u) => u.id === requestedUseCase) ?? (assigned.length === 1 ? assigned[0] : undefined)
  const useCaseId = useCase?.id ?? ''
  const buildingId = useCaseId ? (params.get('building') ?? readStored(lastBuildingKey(useCaseId))) : null
  const [ownTarget, setOwnTarget] = useState<string | null>(null)
  // A data point selected elsewhere (e.g. in the viewer) is no place, and a node of another use case is
  // not in this graph: the app keeps its own.
  const fromHost =
    selection?.classification !== DATA_POINT && (!selection?.useCaseId || selection.useCaseId === useCaseId) ? selection?.nodeId : null
  const targetId = fromHost ?? ownTarget
  const requested = params.get('view')
  const view: View = requested === 'spec' || requested === 'import' ? requested : 'datapoints'
  const [tab, setTab] = useState<LeftTab>('tree')
  const [query, setQuery] = useState('')
  const [debounced, setDebounced] = useState('')
  const [onlyWithDataPoints, setOnlyWithDataPoints] = useState(false)

  useEffect(() => {
    const t = setTimeout(() => setDebounced(query.trim()), 300)
    return () => clearTimeout(t)
  }, [query])

  useEffect(() => {
    if (useCaseId) store(LAST_USE_CASE_KEY, useCaseId)
  }, [useCaseId])
  useEffect(() => {
    if (useCaseId) store(lastBuildingKey(useCaseId), buildingId)
  }, [useCaseId, buildingId])

  const catalog = useQuery({ queryKey: ['catalog'], queryFn: getCatalog, staleTime: Infinity })
  const tree = useQuery({
    queryKey: ['tree', buildingId, useCaseId],
    queryFn: () => getBuildingTree(useCaseId, buildingId!),
    enabled: !!buildingId && !!useCaseId,
  })

  const update = (next: Record<string, string | null>) => {
    const p = new URLSearchParams(params)
    for (const [key, value] of Object.entries(next)) {
      if (value) p.set(key, value)
      else p.delete(key)
    }
    setParams(p, { replace: true })
  }

  const targets = targetsOf(tree.data)
  const searching = debounced.length >= 2

  /** Selects a building object here and in the host, which shows its viewers. */
  const choose = (id: string | null) => {
    setOwnTarget(id)
    const target = id ? targets.get(id) : undefined
    select?.(id ? { nodeId: id, classification: target?.classificationIdentifier, useCaseId } : null)
  }

  /** Opens the host's viewer bar at the selected object, where the viewer "BACnet" shows its data points. */
  const showInViewer =
    select && targetId
      ? () => select({ nodeId: targetId, classification: targets.get(targetId)?.classificationIdentifier, useCaseId }, { showViewers: true })
      : undefined

  return (
    <UseCaseContext.Provider value={useCaseId}>
      <header className="flex flex-wrap items-center gap-x-4 gap-y-2 border-b border-gray-200 bg-white px-4 py-2.5">
        <div>
          <h1 className="text-base font-semibold text-gray-900">BACtwin</h1>
          <p className="text-xs text-gray-500">BACnet-Datenpunkte mit dem Gebäudegraph verknüpfen</p>
        </div>
        <UseCasePicker
          useCases={assigned}
          loading={useCases.isLoading}
          failed={!!useCases.error}
          selectedId={useCaseId || null}
          onSelect={(id) => { setQuery(''); choose(null); update({ useCase: id, building: null }) }}
        />
        {useCaseId && <BuildingPicker selectedId={buildingId} onSelect={(id) => { setQuery(''); choose(null); update({ building: id }) }} />}
        <nav className="flex gap-1 text-sm" aria-label="Ansicht">
          {(
            [
              ['datapoints', 'Datenpunkte'],
              ['spec', 'Betreibervorgabe'],
              ['import', 'Import'],
            ] as [View, string][]
          ).map(([key, label]) => (
            <button
              key={key}
              type="button"
              onClick={() => update({ view: key === 'datapoints' ? null : key })}
              className={`rounded-md px-2.5 py-1 font-medium ${view === key ? 'bg-primary/10 text-primary' : 'text-gray-600 hover:bg-gray-100'}`}
            >
              {label}
            </button>
          ))}
        </nav>
        {view === 'datapoints' && tree.data && (
          <span className="text-xs text-gray-500">{dataPointCount(countDataPoints(tree.data))} im Gebäude</span>
        )}
        {catalog.data && (
          <span className="ml-auto text-xs text-gray-400" title="Version der AMEV-Auswahllisten">
            AMEV-Katalog {catalog.data.version}
          </span>
        )}
      </header>

      {!useCaseId ? (
        <main className="min-h-0 flex-1 overflow-y-auto">
          <NoUseCase loading={useCases.isLoading} error={useCases.error} listed={useCases.data?.listed ?? false} several={assigned.length > 1} />
        </main>
      ) : view === 'spec' ? (
        <main className="min-h-0 flex-1 overflow-y-auto">
          <SpecEditor />
        </main>
      ) : view === 'import' ? (
        <main className="min-h-0 flex-1 overflow-y-auto bg-gray-50">
          <ImportView key={`${useCaseId}/${buildingId ?? ''}`} buildingId={buildingId} useCaseName={useCase ? nameOfUseCase(useCase) : ''} />
        </main>
      ) : (
        <main className="flex min-h-0 flex-1 flex-col overflow-y-auto md:flex-row md:overflow-hidden">
          <aside className="flex max-h-[45vh] w-full shrink-0 flex-col border-b border-gray-200 bg-white md:max-h-none md:w-80 md:border-b-0 md:border-r xl:w-96">
            {!buildingId ? (
              <Hint>Bitte zuerst oben ein Gebäude auswählen.</Hint>
            ) : (
              <>
                <div className="space-y-2 border-b border-gray-100 p-3">
                  <input
                    type="search"
                    value={query}
                    onChange={(e) => setQuery(e.target.value)}
                    placeholder="Bauteil suchen (Name, IFC-Klasse oder GlobalId)…"
                    className="w-full rounded-md border border-gray-300 px-2.5 py-1.5 text-sm"
                    aria-label="Bauteil suchen"
                  />
                  {!searching && (
                    <div className="flex items-center gap-1 text-sm">
                      {(
                        [
                          ['tree', 'Struktur'],
                          ['list', 'Alle Datenpunkte'],
                        ] as [LeftTab, string][]
                      ).map(([key, label]) => (
                        <button
                          key={key}
                          type="button"
                          onClick={() => setTab(key)}
                          className={`rounded-md px-2.5 py-1 font-medium ${tab === key ? 'bg-primary/10 text-primary' : 'text-gray-600 hover:bg-gray-100'}`}
                        >
                          {label}
                        </button>
                      ))}
                      {tab === 'tree' && (
                        <label className="ml-auto flex items-center gap-1 text-xs text-gray-600">
                          <input type="checkbox" checked={onlyWithDataPoints} onChange={(e) => setOnlyWithDataPoints(e.target.checked)} />
                          nur mit Datenpunkten
                        </label>
                      )}
                    </div>
                  )}
                </div>
                <div className="min-h-0 flex-1 overflow-y-auto">
                  {searching ? (
                    <SearchResults buildingId={buildingId} query={debounced} selectedId={targetId} onSelect={choose} />
                  ) : tab === 'list' ? (
                    <BuildingDataPointList buildingId={buildingId} selectedId={targetId} onSelect={choose} />
                  ) : tree.isLoading ? (
                    <Spinner label="Gebäudestruktur wird geladen…" />
                  ) : tree.error ? (
                    <ErrorBox error={tree.error} prefix="Struktur konnte nicht geladen werden" />
                  ) : tree.data ? (
                    <StructureTree tree={tree.data} selectedId={targetId} onSelect={choose} onlyWithDataPoints={onlyWithDataPoints} />
                  ) : null}
                </div>
              </>
            )}
          </aside>

          <section className="min-w-0 flex-1 md:overflow-y-auto">
            {catalog.error ? (
              <ErrorBox error={catalog.error} prefix="AMEV-Katalog konnte nicht geladen werden" />
            ) : buildingId && targetId && catalog.data ? (
              <TargetPanel key={targetId} targetId={targetId} buildingId={buildingId} catalog={catalog.data} onShowInViewer={showInViewer} />
            ) : buildingId && targetId && catalog.isLoading ? (
              <Spinner label="AMEV-Katalog wird geladen…" />
            ) : (
              <Welcome hasBuilding={!!buildingId} />
            )}
          </section>
        </main>
      )}
    </UseCaseContext.Provider>
  )
}

/** The page before a use case is chosen, or while BACtwin has none assigned. */
function NoUseCase({ loading, error, listed, several }: { loading: boolean; error: unknown; listed: boolean; several: boolean }) {
  if (loading) return <Spinner label="Use Cases werden geladen…" />
  if (error) return <ErrorBox error={error} prefix="Use Cases konnten nicht geladen werden" />
  if (several) return <Hint>Bitte oben den Use Case wählen, in dem BACtwin arbeiten soll.</Hint>
  if (!listed) return <Spinner label="Die zugeordneten Use Cases werden gelesen…" />
  return <Hint>BACtwin ist noch kein Use Case zugeordnet. Die Zuordnung nimmt ein Admin in PlatformConfig vor.</Hint>
}

const STEPS: [string, string][] = [
  ['Ort wählen', 'Gebäude, Geschoss, Raum oder Bauteil in der Struktur links – zum Beispiel einen Raum oder ein Lüftungsgerät.'],
  [
    'Datenpunkt anlegen',
    'Der Benutzeradressierungsschlüssel (BAS) nach AMEV BACtwin 2026 entsteht Schritt für Schritt: der Ort aus dem Gebäudegraph, die Funktion aus den AMEV-Katalogen, dazu die BACnet-Adresse. Jede Eingabe wird sofort geprüft.',
  ],
  ['Speichern', 'Der Datenpunkt ist im Gebäudegraph mit dem Ort verknüpft – auffindbar für alle gaeco-Apps, die Viewer-Leiste und die KI.'],
]

/** The right pane before anything is selected: what the app is for, in three steps. */
function Welcome({ hasBuilding }: { hasBuilding: boolean }) {
  return (
    <div className="mx-auto max-w-2xl p-6">
      <h2 className="text-lg font-semibold text-gray-900">Datenpunkte der Gebäudeautomation im Gebäudekontext</h2>
      <p className="mt-1 text-sm text-gray-600">
        BACtwin verknüpft BACnet-Datenpunkte der Gebäudeautomation mit Gebäuden, Geschossen, Räumen und Bauteilen des
        Gebäudegraphen. So ist jeder Datenpunkt einem Ort zugeordnet – ohne herstellerspezifische Datenpunktlisten.
      </p>
      <ol className="mt-4 space-y-3">
        {STEPS.map(([title, text], i) => (
          <li key={title} className="flex gap-3 rounded-lg border border-gray-200 bg-white p-3 shadow-sm">
            <span className="flex h-6 w-6 shrink-0 items-center justify-center rounded-full bg-primary text-xs font-semibold text-white">{i + 1}</span>
            <span>
              <span className="block text-sm font-semibold text-gray-900">{title}</span>
              <span className="block text-sm text-gray-600">{text}</span>
            </span>
          </li>
        ))}
      </ol>
      <p className="mt-4 text-sm font-medium text-primary">{hasBuilding ? 'Links einen Ort wählen, um zu beginnen.' : 'Oben ein Gebäude wählen, um zu beginnen.'}</p>
    </div>
  )
}

export default function BactwinApp({ selection, select }: Partial<PluginProps>) {
  return (
    <PluginShell>
      <BactwinProgressSnackbar />
      <Routes>
        <Route path="/*" element={<BactwinPage selection={selection ?? null} select={select} />} />
      </Routes>
    </PluginShell>
  )
}

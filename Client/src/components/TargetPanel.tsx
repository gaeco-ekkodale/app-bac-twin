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
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { getContext, removeDataPoint } from '../api/bactwin'
import type { Catalog, DataPointContext, DataPointInput, DataPointView, LocationChain, OperatorSpecification, SaveResult } from '../types'
import { BUTTON, BUTTON_OUTLINED, ConfirmBar, Disclosure, ErrorBox, Fields, Notice, Spinner } from '../shared/ui'
import { useUseCase } from '../shared/useCase'
import { basInWords, dataPointTitle, explainBas, functionPart } from '../utils/bas'
import { newInput } from '../utils/catalog'
import { friendlyError } from '../utils/errors'
import { countIssues } from '../utils/issues'
import { bacnetAddress, className, dataPointCount, placeName } from '../utils/labels'
import { BasExplained, BasLine } from './BasExplained'
import { notify } from '../features/progress/progressBoard'
import { DataPointForm } from './DataPointForm'

// After a save or a removal the graph shows the change once the event router has applied the batch;
// the progress snackbar then refetches the context. Without it in this time, the batch is late or rejected.
const CONFIRM_TIMEOUT_MS = 60_000

type Awaiting = { added?: string; removed?: string; text: string }
type Feedback = { tone: 'success' | 'warning'; text: string; nodeId?: string }

const settled = (a: Awaiting, data: DataPointContext | undefined) =>
  !!data &&
  (!a.added || data.dataPoints.some((d) => d.nodeId === a.added)) &&
  (!a.removed || !data.dataPoints.some((d) => d.nodeId === a.removed))

type Mode = { kind: 'list' } | { kind: 'new' } | { kind: 'edit'; dataPoint: DataPointView }

/** Where the object sits: "ekkodale · ekkodale Headquarter (Gebäude-Code 1) · Ebene 0". */
function whereText(loc: LocationChain): string {
  const target = loc.target.id
  const building = loc.building?.name ?? loc.ifcBuilding?.name
  return [
    loc.portfolioName,
    building && `${building}${loc.buildingCode ? ` (Gebäude-Code ${loc.buildingCode})` : ''}`,
    loc.storey && loc.storey.id !== target && placeName(loc.storey.classification, loc.storey.name),
    loc.space && loc.space.id !== target && placeName(loc.space.classification, loc.space.name),
  ]
    .filter(Boolean)
    .join(' · ')
}

/**
 * Right pane: the selected building object, the BACnet data points linked to it and the form. After a
 * save it says what changed in the building graph, once the graph has confirmed it.
 */
export function TargetPanel({
  targetId,
  buildingId,
  catalog,
  onShowInViewer,
}: {
  targetId: string
  buildingId: string
  catalog: Catalog
  /** Opens the host's viewer bar at this object; only inside the PluginHost. */
  onShowInViewer?: () => void
}) {
  const queryClient = useQueryClient()
  const useCase = useUseCase()
  const [mode, setMode] = useState<Mode>({ kind: 'list' })
  const [awaiting, setAwaiting] = useState<Awaiting | null>(null)
  const [confirmed, setConfirmed] = useState<(Awaiting & { buildingId: string }) | null>(null)
  const [feedback, setFeedback] = useState<Feedback | null>(null)
  const [confirmRemove, setConfirmRemove] = useState<string | null>(null)

  const context = useQuery({
    queryKey: ['context', targetId, useCase],
    queryFn: () => getContext(useCase, targetId),
  })

  if (awaiting && settled(awaiting, context.data)) {
    setFeedback({ tone: 'success', text: awaiting.text, nodeId: awaiting.added })
    setAwaiting(null)
    setConfirmed({ ...awaiting, buildingId })
  }

  // Once per confirmed change: the snackbar, and the lists reload with the confirmed graph.
  useEffect(() => {
    if (!confirmed) return
    notify({ severity: 'success', title: confirmed.text })
    void queryClient.invalidateQueries({ queryKey: ['tree', confirmed.buildingId] })
    void queryClient.invalidateQueries({ queryKey: ['buildingDataPoints', confirmed.buildingId] })
    void queryClient.invalidateQueries({ queryKey: ['search', confirmed.buildingId] })
  }, [confirmed, queryClient])

  useEffect(() => {
    if (!awaiting) return
    const timer = setTimeout(() => {
      setFeedback({
        tone: 'warning',
        text: 'Der Gebäudegraph hat die Änderung noch nicht bestätigt. Die Liste aktualisiert sich, sobald die Bestätigung kommt; eine abgelehnte Änderung zeigt der Event Router.',
      })
      setAwaiting(null)
    }, CONFIRM_TIMEOUT_MS)
    return () => clearTimeout(timer)
  }, [awaiting])

  const data = context.data
  const place = data ? placeName(data.location.target.classification, data.location.target.name) : ''

  const remove = useMutation({
    mutationFn: ({ nodeId }: { nodeId: string; title: string }) => removeDataPoint(useCase, targetId, nodeId),
    onSuccess: (result, { title }) => {
      setConfirmRemove(null)
      setFeedback(null)
      setAwaiting({ removed: result.nodeId, text: `„${title}“ ist von ${place} entfernt.` })
    },
    onError: (error) => notify({ severity: 'error', title: 'Entfernen fehlgeschlagen', detail: friendlyError(error).message }),
  })

  const onSaved = (result: SaveResult, input: DataPointInput) => {
    setMode({ kind: 'list' })
    const title = dataPointTitle(input, catalog)
    const warned = result.warnings.length ? ` (mit ${countIssues(result.warnings.length, 'Warning')})` : ''
    const text = {
      created: `„${title}“ ist mit ${place} im Gebäudegraph verknüpft.${warned}`,
      updated: `Die Änderungen an „${title}“ sind im Gebäudegraph gespeichert.${warned}`,
      replaced: `„${title}“ ist unter dem neuen Schlüssel mit ${place} verknüpft, der alte Eintrag ist entfernt.${warned}`,
      unchanged: 'Keine Änderung – es gab nichts zu speichern.',
    }[result.status]
    if (result.status === 'unchanged') {
      notify({ severity: 'info', title: text })
      return
    }
    setAwaiting({ added: result.nodeId, removed: result.previousNodeId ?? undefined, text })
  }

  const open = (next: Mode) => {
    setFeedback(null)
    setConfirmRemove(null)
    setMode(next)
  }

  if (context.isLoading) return <Spinner label="Ort und Datenpunkte werden geladen…" />
  if (context.error) return <ErrorBox error={context.error} prefix="Datenpunkte können hier nicht angelegt werden" />
  if (!data) return null
  const loc = data.location
  const where = whereText(loc)

  if (mode.kind !== 'list') {
    const editing = mode.kind === 'edit'
    const initial = editing ? mode.dataPoint.input : newInput(data.ortsSuggestions, data.specification.teilanlagen)
    return (
      <div className="mx-auto max-w-6xl space-y-4 p-4">
        <div>
          <h2 className="text-lg font-semibold text-gray-900">
            {editing ? `Datenpunkt bearbeiten: ${dataPointTitle(mode.dataPoint.input, catalog)}` : `Neuer Datenpunkt für ${place}`}
          </h2>
          {where && <p className="text-sm text-gray-500">{where}</p>}
          <p className="mt-1 max-w-3xl text-sm text-gray-600">
            {editing
              ? 'Ändert sich dabei der Schlüssel (BAS), legt BACtwin den Datenpunkt unter dem neuen Schlüssel an und entfernt den alten Eintrag.'
              : 'Der Benutzeradressierungsschlüssel (BAS) nach AMEV BACtwin 2026 entsteht in drei Schritten. Jede Eingabe wird sofort geprüft, und der Schlüssel zeigt zu jedem Teil, was er bedeutet.'}
          </p>
        </div>
        <DataPointForm
          key={editing ? mode.dataPoint.nodeId : 'new'}
          targetId={targetId}
          context={data}
          catalog={catalog}
          initial={initial}
          editedNodeId={editing ? mode.dataPoint.nodeId : null}
          onSaved={onSaved}
          onCancel={() => open({ kind: 'list' })}
        />
      </div>
    )
  }

  const visible = data.dataPoints.filter((d) => d.nodeId !== awaiting?.removed)

  return (
    <div className="mx-auto max-w-4xl space-y-4 p-4">
      <section className="rounded-lg border border-gray-200 bg-white px-4 py-3 shadow-sm">
        <p className="text-xs font-medium uppercase tracking-wide text-gray-500">{className(loc.target.classification)}</p>
        <h2 className="text-lg font-semibold text-gray-900">{place}</h2>
        {where && <p className="text-sm text-gray-500">{where}</p>}
        <div className="mt-2">
          <Disclosure summary="Technische Details">
            <Fields
              rows={[
                ['Name im Modell', loc.target.name ?? '—'],
                ['IFC-Klasse', loc.target.classification],
                ['IFC-Gebäude', loc.ifcBuilding?.name ?? '—'],
                ['Betreibervorgabe', data.specification.name],
                ['Knoten-ID', <span className="font-mono text-xs">{loc.target.id}</span>],
              ]}
            />
            <p className="mt-2 text-xs text-gray-500">
              BACtwin speichert jeden Datenpunkt als eigenen Knoten und verknüpft ihn mit diesem Objekt. Das Objekt selbst bleibt
              unverändert.
            </p>
          </Disclosure>
        </div>
      </section>

      {awaiting && <Notice tone="progress">{awaiting.removed && !awaiting.added ? 'Wird aus dem Gebäudegraph entfernt …' : 'Wird im Gebäudegraph gespeichert …'}</Notice>}
      {feedback && (
        <Notice
          tone={feedback.tone}
          action={
            feedback.tone === 'success' && feedback.nodeId && onShowInViewer ? (
              <button type="button" onClick={onShowInViewer} className={BUTTON_OUTLINED}>
                In der Viewer-Leiste zeigen
              </button>
            ) : undefined
          }
        >
          {feedback.text}
        </Notice>
      )}

      <section className="rounded-lg border border-gray-200 bg-white shadow-sm">
        <header className="flex flex-wrap items-start gap-3 border-b border-gray-100 px-4 py-3">
          <div className="min-w-0 flex-1">
            <h2 className="text-sm font-semibold text-gray-800">
              BACnet-Datenpunkte{visible.length ? ` (${visible.length})` : ''}
            </h2>
            <p className="text-sm text-gray-500">
              Datenpunkte der Gebäudeautomation an {place}, jeweils mit Benutzeradressierungsschlüssel (BAS) nach AMEV BACtwin 2026 und
              BACnet-Adresse.
            </p>
          </div>
          {visible.length > 0 && (
            <button type="button" onClick={() => open({ kind: 'new' })} className={BUTTON}>
              + Neuer Datenpunkt
            </button>
          )}
        </header>
        <div className="p-4">
          {!visible.length ? (
            <div className="rounded-md border border-dashed border-gray-300 px-4 py-6 text-center">
              <p className="text-sm font-medium text-gray-800">Mit {place} ist noch kein Datenpunkt verknüpft.</p>
              <p className="mx-auto mt-1 max-w-md text-sm text-gray-500">
                Beim Anlegen schlägt BACtwin den Ort aus dem Gebäudegraph vor; die Funktion kommt aus den AMEV-Katalogen.
              </p>
              <button type="button" onClick={() => open({ kind: 'new' })} className={`${BUTTON} mt-3`}>
                + Ersten Datenpunkt anlegen
              </button>
            </div>
          ) : (
            <ul className="space-y-3">
              {visible.map((d) => (
                <DataPointItem
                  key={d.nodeId}
                  dataPoint={d}
                  catalog={catalog}
                  spec={data.specification}
                  place={place}
                  fresh={feedback?.tone === 'success' && feedback.nodeId === d.nodeId}
                  confirming={confirmRemove === d.nodeId}
                  removing={remove.isPending && remove.variables?.nodeId === d.nodeId}
                  onEdit={() => open({ kind: 'edit', dataPoint: d })}
                  onAskRemove={() => setConfirmRemove(d.nodeId)}
                  onCancelRemove={() => setConfirmRemove(null)}
                  onRemove={(title) => remove.mutate({ nodeId: d.nodeId, title })}
                />
              ))}
            </ul>
          )}
          {visible.length > 0 && <p className="mt-3 text-xs text-gray-500">{dataPointCount(visible.length)} an {place}.</p>}
        </div>
      </section>
    </div>
  )
}

function DataPointItem({
  dataPoint,
  catalog,
  spec,
  place,
  fresh,
  confirming,
  removing,
  onEdit,
  onAskRemove,
  onCancelRemove,
  onRemove,
}: {
  dataPoint: DataPointView
  catalog: Catalog
  spec: OperatorSpecification
  place: string
  /** Just saved: highlighted and with its key explained. */
  fresh: boolean
  confirming: boolean
  removing: boolean
  onEdit: () => void
  onAskRemove: () => void
  onCancelRemove: () => void
  onRemove: (title: string) => void
}) {
  const input = dataPoint.input
  const title = dataPointTitle(input, catalog)
  const { funktionsBas, separator } = functionPart(dataPoint.bas, dataPoint.ortsBas)
  const parts = explainBas({ input, catalog, funktionsBas, separator, ortsBlocks: spec.ortsBlocks })
  const words = basInWords(parts)

  return (
    <li className={`rounded-lg border p-3 ${fresh ? 'border-green-300 ring-2 ring-green-100' : 'border-gray-200'}`}>
      <div className="flex flex-wrap items-start gap-2">
        <div className="min-w-0 flex-1">
          <p className="font-medium text-gray-900">
            {title}
            {fresh && <span className="ml-2 rounded bg-green-50 px-1.5 py-0.5 text-[10px] font-semibold uppercase text-green-700">neu</span>}
          </p>
          <p className="text-sm text-gray-500">{bacnetAddress(input)}</p>
        </div>
        <div className="flex shrink-0 gap-1">
          <button type="button" className="rounded-md px-2 py-1 text-xs font-medium text-primary hover:bg-primary/5" onClick={onEdit}>
            Bearbeiten
          </button>
          <button type="button" className="rounded-md px-2 py-1 text-xs font-medium text-red-700 hover:bg-red-50 disabled:opacity-50" disabled={removing} onClick={onAskRemove}>
            Entfernen…
          </button>
        </div>
      </div>
      <div className="mt-2">
        <BasLine ortsBas={dataPoint.ortsBas} funktionsBas={funktionsBas} separator={separator} />
      </div>
      {words && <p className="mt-0.5 text-xs text-gray-500">{words}</p>}
      <div className="mt-2">
        <Disclosure summary="Schlüssel Block für Block" defaultOpen={fresh}>
          <BasExplained parts={parts} />
        </Disclosure>
      </div>
      {confirming && (
        <div className="mt-3">
          <ConfirmBar
            danger
            text={`„${title}“ von ${place} entfernen? Hängt der Datenpunkt an keinem anderen Objekt, wird er aus dem Gebäudegraph gelöscht.`}
            confirmLabel="Entfernen"
            busyLabel="Wird entfernt…"
            busy={removing}
            onConfirm={() => onRemove(title)}
            onCancel={onCancelRemove}
          />
        </div>
      )}
    </li>
  )
}

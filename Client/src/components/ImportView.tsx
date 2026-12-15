// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

import { ReactNode, useEffect, useMemo, useRef, useState } from 'react'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { getBuildingDataPoints, getImports, revokeImport, runImport } from '../api/bactwin'
import { BUTTON_OUTLINED, BUTTON, ConfirmBar, ErrorBox, Hint, Section, Spinner } from '../shared/ui'
import { useUseCase } from '../shared/useCase'
import type { ImportOptions, ImportPlace, ImportResult, ImportRow, ImportRowStatus, ImportTarget } from '../types'
import { className as classLabel } from '../utils/labels'

// Rows by their worst message; a filter is a set of these, empty shows every row.
type Category = 'ok' | 'warnings' | 'errors'
type Filter = Category[]
type StepState = 'done' | 'current' | 'todo'

const STATUS: Record<ImportRowStatus, [string, string]> = {
  new: ['neu', 'bg-primary/5 text-primary'],
  existing: ['vorhanden', 'bg-gray-100 text-gray-700'],
  error: ['Fehler', 'bg-red-50 text-red-700'],
  created: ['angelegt', 'bg-green-50 text-green-700'],
  updated: ['aktualisiert', 'bg-green-50 text-green-700'],
  replaced: ['ersetzt', 'bg-green-50 text-green-700'],
  unchanged: ['unverändert', 'bg-gray-100 text-gray-700'],
  failed: ['fehlgeschlagen', 'bg-red-50 text-red-700'],
}

const MATCH: Record<ImportPlace['match'], string> = {
  Manual: 'manuell',
  Space: 'Raum gefunden',
  Storey: 'Geschoss gefunden',
  Building: 'nicht gefunden – Gebäude',
  None: 'kein IFC-Modell',
}

// Options cannot be styled: rooms are indented with no-break spaces.
const INDENT = '\u00a0'.repeat(3)

const SAVED: ImportRowStatus[] = ['created', 'updated', 'replaced', 'unchanged']

const DEFAULTS: ImportOptions = { deviceInstance: 1100, instanceStart: 1, sourceFromFile: true, placeMap: {} }

const PRIMARY = BUTTON
const SECONDARY = BUTTON_OUTLINED

const hasErrors = (r: ImportRow) => r.status === 'error' || r.status === 'failed'
const hasWarnings = (r: ImportRow) => !hasErrors(r) && r.issues.some((i) => i.severity === 'Warning')
const category = (r: ImportRow): Category => (hasErrors(r) ? 'errors' : hasWarnings(r) ? 'warnings' : 'ok')
const READY: Filter = ['ok', 'warnings']
const sameFilter = (a: Filter, b: Filter) => a.length === b.length && a.every((c) => b.includes(c))

const sameAddressing = (a: ImportOptions, b: ImportOptions) =>
  a.deviceInstance === b.deviceInstance && a.instanceStart === b.instanceStart && a.sourceFromFile === b.sourceFromFile

/**
 * Mass import of data points from an AKS list (.xlsx, e.g. the EPLAN export), guided in four steps:
 * choose the file, set the BACnet addressing and check the list, map the places of the list to the
 * building, review the rows and import. Imports can be taken back (removes every data point they created).
 */
/** Imports into the building of the use case chosen in the header (useCaseName: its name, shown as the target). */
export function ImportView({ buildingId, useCaseName }: { buildingId: string | null; useCaseName: string }) {
  const queryClient = useQueryClient()
  const useCase = useUseCase()
  const [file, setFile] = useState<File | null>(null)
  const [options, setOptions] = useState<ImportOptions>(DEFAULTS)
  // The options the shown result was checked with; importing uses exactly these.
  const [checked, setChecked] = useState<ImportOptions | null>(null)
  const [result, setResult] = useState<ImportResult | null>(null)
  const [filter, setFilter] = useState<Filter>([])
  const [confirming, setConfirming] = useState(false)

  const preview = useMutation({
    mutationFn: (next: ImportOptions) => runImport(useCase, buildingId!, file!, next, false),
    onSuccess: (r, next) => {
      setResult(r)
      setChecked(next)
    },
  })
  const apply = useMutation({
    mutationFn: (used: ImportOptions) => runImport(useCase, buildingId!, file!, used, true),
    onSuccess: (r) => {
      setResult(r)
      setFilter([])
      setConfirming(false)
      void queryClient.invalidateQueries({ queryKey: ['imports', buildingId] })
    },
  })

  if (!buildingId) return <Hint>Bitte zuerst oben ein Gebäude auswählen, in das importiert werden soll.</Hint>

  const reset = (next: File | null) => {
    setFile(next)
    setResult(null)
    setChecked(null)
    setFilter([])
    setConfirming(false)
    setOptions((o) => ({ ...o, placeMap: {} }))
    preview.reset()
    apply.reset()
  }

  const check = (next: ImportOptions = options) => {
    setOptions(next)
    if (file) preview.mutate(next)
  }

  const assign = (key: string, targetId: string) => {
    const placeMap = { ...options.placeMap }
    if (targetId) placeMap[key] = targetId
    else delete placeMap[key]
    check({ ...options, placeMap })
  }

  const busy = preview.isPending || apply.isPending
  const applied = result?.applied ?? false
  const stale = !!result && !applied && !!checked && !sameAddressing(options, checked)
  const step = !file ? 1 : !result || stale ? 2 : applied ? 5 : 3
  const state = (n: number): StepState => (n < step || (n === 4 && applied) ? 'done' : n === step || (n === 4 && step === 3) ? 'current' : 'todo')

  return (
    <div className="mx-auto max-w-7xl space-y-4 p-4">
      <div>
        <h2 className="text-lg font-semibold text-gray-900">AKS-Liste importieren</h2>
        <p className="mt-1 max-w-3xl text-sm text-gray-600">
          Eine vorhandene Datenpunktliste (AKS-Liste, z. B. der EPLAN-Export) auf einmal übernehmen. BACtwin prüft jede Zeile wie im
          Formular, ordnet sie Räumen und Geschossen zu und verknüpft die gültigen Datenpunkte mit dem Gebäudegraph. Ein Import lässt sich
          vollständig zurücknehmen.
        </p>
        <p className="mt-1 text-sm text-gray-600">
          Ziel: Use Case <span className="font-medium text-gray-900">{useCaseName}</span>
        </p>
      </div>

      <Step n={1} title="Liste auswählen" state={state(1)}>
        <FilePicker file={file} disabled={busy || applied} onFile={reset} />
      </Step>

      <Step
        n={2}
        title="BACnet-Adressen festlegen und Liste prüfen"
        state={state(2)}
        hint="Die AKS-Liste enthält keine BACnet-Adressen. Der Import hängt alle Objekte an ein Device und vergibt die Objekt-Instanzen je Objekttyp fortlaufend (belegte Nummern werden übersprungen)."
      >
        <div className="flex flex-wrap items-end gap-4 text-sm">
          <label className="flex flex-col gap-1">
            <span className="text-gray-600">Device-Instanz</span>
            <input
              type="number"
              min={0}
              max={4194302}
              value={options.deviceInstance}
              disabled={applied}
              onChange={(e) => setOptions({ ...options, deviceInstance: Number(e.target.value) })}
              className="w-32 rounded-md border border-gray-300 px-2 py-1.5"
            />
          </label>
          <label className="flex flex-col gap-1">
            <span className="text-gray-600">Erste Objekt-Instanz je Objekttyp</span>
            <input
              type="number"
              min={0}
              max={4194302}
              value={options.instanceStart}
              disabled={applied}
              onChange={(e) => setOptions({ ...options, instanceStart: Number(e.target.value) })}
              className="w-32 rounded-md border border-gray-300 px-2 py-1.5"
            />
          </label>
          <label className="flex items-center gap-2 pb-2">
            <input
              type="checkbox"
              checked={options.sourceFromFile}
              disabled={applied}
              onChange={(e) => setOptions({ ...options, sourceFromFile: e.target.checked })}
            />
            Informationsquelle aus der Liste übernehmen (Level 2, z. B. ASP01)
          </label>
          {!applied && (
            <button type="button" disabled={!file || busy} onClick={() => check()} className={PRIMARY}>
              {preview.isPending ? 'Prüft…' : result ? 'Erneut prüfen' : 'Liste prüfen'}
            </button>
          )}
        </div>
        {stale && <p className="mt-2 text-sm text-amber-700">Die Einstellungen wurden geändert – bitte die Liste erneut prüfen.</p>}
        <p className="mt-3 text-xs text-gray-500">
          Jede Zeile wird gegen den AMEV-Katalog und die Betreibervorgabe geprüft wie im Formular. Den Orts-BAS bildet der
          Import aus dem Ort im Gebäudegraph. Gespeichert werden nur Zeilen ohne Fehler.
        </p>
        {preview.error && <ErrorBox error={preview.error} prefix="Prüfung fehlgeschlagen" />}
        {preview.isPending && !result && <Spinner label="Liste wird gelesen und geprüft…" />}
      </Step>

      <Step
        n={3}
        title={result ? `Orte der Liste zuordnen (${result.places.length})` : 'Orte der Liste zuordnen'}
        state={state(3)}
        hint="Jeder Ort der Liste (Geschoss / Raum) wird einem Geschoss oder Raum im Gebäude zugeordnet. Passt die Zuordnung nicht, hier ein anderes Ziel wählen – die Liste wird dann neu geprüft."
      >
        {result && (
          <div className="overflow-x-auto">
          <table className="w-full text-sm">
            <thead className="text-left text-xs uppercase tracking-wide text-gray-500">
              <tr>
                <th className="py-1 pr-3">Ort in der Liste</th>
                <th className="py-1 pr-3">Zeilen</th>
                <th className="py-1 pr-3">Ziel im Gebäude</th>
                <th className="py-1">Zuordnung</th>
              </tr>
            </thead>
            <tbody>
              {result.places.map((p) => (
                <tr key={p.key} className="border-t border-gray-100">
                  <td className="py-1.5 pr-3">
                    <span className="font-mono">{p.key}</span>
                    {p.description && <span className="ml-2 text-gray-500">{p.description}</span>}
                  </td>
                  <td className="py-1.5 pr-3">{p.rows}</td>
                  <td className="py-1.5 pr-3">
                    <TargetSelect
                      targets={result.targets}
                      value={options.placeMap[p.key] ?? p.targetId ?? ''}
                      disabled={busy || applied || stale}
                      onChange={(id) => assign(p.key, id)}
                    />
                  </td>
                  <td className={`py-1.5 text-xs ${p.match === 'Building' || p.match === 'None' ? 'text-amber-700' : 'text-gray-500'}`}>
                    {MATCH[p.match]}
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
          </div>
        )}
      </Step>

      <Step
        n={4}
        title={applied ? 'Importiert' : 'Zeilen prüfen und importieren'}
        state={state(4)}
        aside={
          result &&
          (applied ? (
            <button type="button" onClick={() => reset(null)} className={PRIMARY}>
              Weitere Liste importieren
            </button>
          ) : (
            <button
              type="button"
              disabled={busy || stale || confirming || result.summary.ready === 0}
              onClick={() => setConfirming(true)}
              className={BUTTON}
            >
              {apply.isPending ? 'Importiert…' : `${result.summary.ready} Datenpunkte importieren`}
            </button>
          ))
        }
      >
        {result && (
          <div className="space-y-3">
            {confirming && !applied && (
              <ConfirmBar
                text={`${result.summary.ready} Datenpunkte in den Use Case „${useCaseName}“ importieren? Zeilen mit Fehlern werden übersprungen; der Import lässt sich unten wieder zurücknehmen.`}
                confirmLabel="Importieren"
                busyLabel="Importiert…"
                busy={apply.isPending}
                onConfirm={() => apply.mutate(checked ?? options)}
                onCancel={() => setConfirming(false)}
              />
            )}
            <Summary result={result} buildingId={buildingId} filter={filter} onFilter={setFilter} />
            {apply.error && <ErrorBox error={apply.error} prefix="Import fehlgeschlagen" />}
            <Rows rows={result.rows} targets={result.targets} filter={filter} onFilter={setFilter} />
          </div>
        )}
      </Step>

      <ImportHistory
        buildingId={buildingId}
        onRevoked={(id) => {
          // The data points of the shown import are gone: start over with the same file.
          if (result?.importId === id) reset(file)
        }}
      />
    </div>
  )
}

function Step({
  n,
  title,
  state,
  hint,
  aside,
  children,
}: {
  n: number
  title: string
  state: StepState
  hint?: string
  aside?: ReactNode
  children?: ReactNode
}) {
  const badge =
    state === 'done'
      ? 'bg-green-600 text-white'
      : state === 'current'
        ? 'bg-primary text-white'
        : 'bg-gray-200 text-gray-500'
  return (
    <section
      className={`rounded-lg border bg-white shadow-sm ${state === 'current' ? 'border-primary/40' : 'border-gray-200'}`}
      aria-current={state === 'current' ? 'step' : undefined}
    >
      <header className="flex items-center gap-3 border-b border-gray-100 px-4 py-2.5">
        <span className={`flex h-6 w-6 shrink-0 items-center justify-center rounded-full text-xs font-semibold ${badge}`}>
          {state === 'done' ? '✓' : n}
        </span>
        <h3 className={`text-sm font-semibold ${state === 'todo' ? 'text-gray-400' : 'text-gray-900'}`}>{title}</h3>
        {state !== 'todo' && aside && <div className="ml-auto">{aside}</div>}
      </header>
      {state !== 'todo' && (
        <div className="space-y-2 px-4 py-3">
          {hint && <p className="text-xs text-gray-500">{hint}</p>}
          {children}
        </div>
      )}
    </section>
  )
}

function FilePicker({ file, disabled, onFile }: { file: File | null; disabled: boolean; onFile: (file: File) => void }) {
  const input = useRef<HTMLInputElement>(null)
  const [over, setOver] = useState(false)
  return (
    <div
      onDragOver={(e) => {
        e.preventDefault()
        if (!disabled) setOver(true)
      }}
      onDragLeave={() => setOver(false)}
      onDrop={(e) => {
        e.preventDefault()
        setOver(false)
        const dropped = e.dataTransfer.files[0]
        if (!disabled && dropped) onFile(dropped)
      }}
      className={`flex flex-wrap items-center gap-3 rounded-md border-2 border-dashed px-4 py-4 text-sm ${over ? 'border-primary/60 bg-primary/5' : 'border-gray-200'}`}
    >
      <input
        ref={input}
        type="file"
        accept=".xlsx,application/vnd.openxmlformats-officedocument.spreadsheetml.sheet"
        className="hidden"
        onChange={(e) => {
          const chosen = e.target.files?.[0]
          // Clear the input so that choosing the same file again (e.g. after taking an import back) fires again.
          e.target.value = ''
          if (chosen) onFile(chosen)
        }}
        aria-label="AKS-Liste auswählen"
      />
      <button type="button" disabled={disabled} onClick={() => input.current?.click()} className={file ? SECONDARY : PRIMARY}>
        {file ? 'Andere Datei wählen…' : 'Datei auswählen…'}
      </button>
      {file ? (
        <span className="text-gray-800">
          <span className="font-medium">{file.name}</span>
          <span className="ml-2 text-gray-500">{(file.size / 1024).toFixed(0)} KB</span>
        </span>
      ) : (
        <span className="text-gray-500">oder hierher ziehen – Excel-Datei (.xlsx), z. B. der EPLAN-Export der AKS-Liste</span>
      )}
    </div>
  )
}

function TargetSelect({
  targets,
  value,
  disabled,
  onChange,
}: {
  targets: ImportTarget[]
  value: string
  disabled: boolean
  onChange: (id: string) => void
}) {
  return (
    <select
      value={value}
      disabled={disabled}
      onChange={(e) => onChange(e.target.value)}
      className="w-full max-w-md rounded-md border border-gray-300 bg-white px-2 py-1 text-sm"
      aria-label="Ziel im Gebäude"
    >
      <option value="">– automatisch –</option>
      {targetGroups(targets).map((group) => (
        <optgroup key={group.label} label={group.label}>
          {group.targets.map((t) => (
            <option key={t.id} value={t.id}>
              {t.classification === 'IfcSpace'
                ? // the storey again: a closed select shows the option alone
                  `${INDENT}└ Raum ${t.name ?? '?'} · ${t.storey ?? ''}`
                : t.classification === 'IfcBuildingStorey'
                  ? `Ganzes Geschoss ${t.name ?? ''}`
                  : `Ganzes Gebäude ${t.name ?? ''}`}
            </option>
          ))}
        </optgroup>
      ))}
    </select>
  )
}

/** Building first, then one group per storey: the storey itself, its rooms below it. */
function targetGroups(targets: ImportTarget[]): { label: string; targets: ImportTarget[] }[] {
  const groups: { label: string; targets: ImportTarget[] }[] = []
  for (const t of targets) {
    const label = t.classification === 'IfcBuildingStorey' || t.classification === 'IfcSpace' ? `Geschoss ${t.storey ?? '?'}` : 'Gebäude'
    const group = groups.find((g) => g.label === label)
    if (group) group.targets.push(t)
    else groups.push({ label, targets: [t] })
  }
  return groups
}

function targetLabel(t: ImportTarget | undefined): string {
  if (!t) return '—'
  const kind = classLabel(t.classification)
  if (t.classification === 'IfcSpace') return `${kind} ${t.name ?? '?'} (${t.storey ?? ''})`
  return `${kind} ${t.name ?? '?'}`
}

function Summary({
  result,
  buildingId,
  filter,
  onFilter,
}: {
  result: ImportResult
  buildingId: string
  filter: Filter
  onFilter: (f: Filter) => void
}) {
  const s = result.summary
  const savedIds = useMemo(
    () => new Set(result.rows.filter((r) => SAVED.includes(r.status) && r.nodeId).map((r) => r.nodeId!)),
    [result],
  )
  // After the import: the data points show once the graph has applied the batch; the progress snackbar
  // then refetches this query.
  const useCase = useUseCase()
  const points = useQuery({
    queryKey: ['buildingDataPoints', buildingId, 'import', result.importId, useCase],
    queryFn: () => getBuildingDataPoints(useCase, buildingId),
    enabled: result.applied && savedIds.size > 0,
  })
  const confirmed = (points.data ?? []).filter((d) => savedIds.has(d.nodeId)).length
  const queryClient = useQueryClient()
  const complete = savedIds.size > 0 && confirmed === savedIds.size
  useEffect(() => {
    // Structure and lists of the building show the new data points right away.
    if (complete) void queryClient.invalidateQueries({ queryKey: ['tree', buildingId] })
  }, [complete, buildingId, queryClient])

  // Every count filters the rows below to the rows it counts.
  const chip = (label: string, value: number, tone: string, rows: Filter) => (
    <button
      type="button"
      onClick={() => onFilter(rows)}
      aria-pressed={sameFilter(filter, rows)}
      title="Nur diese Zeilen zeigen"
      className={`rounded-md px-2.5 py-1 text-sm font-medium hover:brightness-95 ${tone} ${sameFilter(filter, rows) ? 'ring-2 ring-primary/50' : ''}`}
    >
      {value} {label}
    </button>
  )

  return (
    <div className="flex flex-wrap items-center gap-2 rounded-lg border border-gray-200 bg-white px-4 py-3 shadow-sm">
      <span className="mr-2 text-sm text-gray-700">
        <span className="font-medium">{result.fileName}</span> · Blatt {result.sheet}
      </span>
      {chip('Zeilen', s.rows, 'bg-gray-100 text-gray-700', [])}
      {result.applied ? (
        <>
          {chip('gespeichert', s.saved, 'bg-green-50 text-green-700', READY)}
          {s.failed > 0 && chip('fehlgeschlagen', s.failed, 'bg-red-50 text-red-700', ['errors'])}
          {chip('übersprungen (Fehler)', s.withErrors, 'bg-red-50 text-red-700', ['errors'])}
          {savedIds.size > 0 && (
            <span className={`ml-auto text-sm ${confirmed === savedIds.size ? 'text-green-700' : 'text-gray-600'}`}>
              {confirmed === savedIds.size ? '✓ ' : ''}im Gebäudegraph bestätigt: {confirmed}/{savedIds.size}
            </span>
          )}
        </>
      ) : (
        <>
          {chip('bereit', s.ready, 'bg-primary/5 text-primary', READY)}
          {chip('davon mit Warnungen', s.withWarnings, 'bg-amber-50 text-amber-800', ['warnings'])}
          {chip('mit Fehlern', s.withErrors, 'bg-red-50 text-red-700', ['errors'])}
        </>
      )}
    </div>
  )
}

function Rows({
  rows,
  targets,
  filter,
  onFilter,
}: {
  rows: ImportRow[]
  targets: ImportTarget[]
  filter: Filter
  onFilter: (f: Filter) => void
}) {
  const byId = useMemo(() => new Map(targets.map((t) => [t.id, t])), [targets])
  const shown = filter.length ? rows.filter((r) => filter.includes(category(r))) : rows
  const counts: Record<Category, number> = { ok: 0, warnings: 0, errors: 0 }
  for (const r of rows) counts[category(r)]++
  const toggle = (c: Category) => {
    const next = filter.includes(c) ? filter.filter((x) => x !== c) : [...filter, c]
    onFilter(next.length === 3 ? [] : next)
  }
  const pill = (active: boolean) =>
    `rounded-md px-2.5 py-1 font-medium ${active ? 'bg-primary/10 text-primary' : 'text-gray-600 hover:bg-gray-100'}`

  return (
    <>
      <div className="mb-3 flex flex-wrap items-center gap-1 text-sm">
        <button type="button" onClick={() => onFilter([])} aria-pressed={!filter.length} className={pill(!filter.length)}>
          Alle ({rows.length})
        </button>
        <span className="mx-1 text-gray-300">|</span>
        {(
          [
            ['ok', 'Ohne Meldung', '✓'],
            ['warnings', 'Warnungen', '!'],
            ['errors', 'Fehler', '✕'],
          ] as [Category, string, string][]
        ).map(([key, label, mark]) => (
          <button
            key={key}
            type="button"
            onClick={() => toggle(key)}
            aria-pressed={filter.includes(key)}
            className={pill(filter.includes(key))}
          >
            <span className="mr-1">{filter.includes(key) ? '☑' : '☐'}</span>
            {mark} {label} ({counts[key]})
          </button>
        ))}
        <span className="ml-2 text-xs text-gray-500">{shown.length} angezeigt</span>
      </div>
      <div className="overflow-x-auto">
        <table className="w-full text-sm">
          <thead className="text-left text-xs uppercase tracking-wide text-gray-500">
            <tr>
              <th className="py-1 pr-3">Zeile</th>
              <th className="py-1 pr-3">BAS (neu) / Liste</th>
              <th className="py-1 pr-3">BACnet</th>
              <th className="py-1 pr-3">Ziel</th>
              <th className="py-1 pr-3">Status</th>
              <th className="py-1">Meldungen</th>
            </tr>
          </thead>
          <tbody>
            {shown.map((r) => {
              const [label, tone] = STATUS[r.status]
              return (
                <tr key={r.row} className="border-t border-gray-100 align-top">
                  <td className="py-1.5 pr-3 text-gray-500">{r.row}</td>
                  <td className="py-1.5 pr-3">
                    <div className="break-all font-mono text-xs text-gray-900">{r.bas ?? '—'}</div>
                    {r.sourceBas && <div className="break-all font-mono text-[11px] text-gray-400">{r.sourceBas}</div>}
                    {r.input.description && <div className="text-xs text-gray-600">{r.input.description}</div>}
                  </td>
                  <td className="whitespace-nowrap py-1.5 pr-3 font-mono text-xs">
                    {r.input.objectType ?? '?'}:{r.input.objectInstance ?? '?'}
                    <div className="text-[11px] text-gray-400">{r.input.objectTemplate}</div>
                  </td>
                  <td className="py-1.5 pr-3 text-xs">{targetLabel(r.targetId ? byId.get(r.targetId) : undefined)}</td>
                  <td className="py-1.5 pr-3">
                    <span className={`whitespace-nowrap rounded px-1.5 py-0.5 text-xs font-medium ${tone}`}>{label}</span>
                  </td>
                  <td className="py-1.5 text-xs">
                    {r.issues.map((i, n) => (
                      <div key={n} className={i.severity === 'Error' ? 'text-red-700' : 'text-amber-700'}>
                        {i.severity === 'Error' ? '✕' : '!'} {i.message}
                      </div>
                    ))}
                  </td>
                </tr>
              )
            })}
          </tbody>
        </table>
        {shown.length === 0 && <Hint>Keine Zeilen in dieser Auswahl.</Hint>}
      </div>
    </>
  )
}

function ImportHistory({ buildingId, onRevoked }: { buildingId: string; onRevoked: (importId: string) => void }) {
  const queryClient = useQueryClient()
  const useCase = useUseCase()
  const [confirming, setConfirming] = useState<string | null>(null)
  const imports = useQuery({
    queryKey: ['imports', buildingId, useCase],
    queryFn: () => getImports(useCase, buildingId),
  })
  const revoke = useMutation({
    mutationFn: (importId: string) => revokeImport(useCase, importId),
    onSuccess: (_, importId) => {
      setConfirming(null)
      onRevoked(importId)
      void queryClient.invalidateQueries({ queryKey: ['imports', buildingId] })
      // Tree and lists follow once the graph has applied the batch (progress snackbar).
    },
  })

  return (
    <Section title="Bisherige Importe in dieses Gebäude">
      {imports.isLoading ? (
        <Spinner />
      ) : imports.error ? (
        <ErrorBox error={imports.error} prefix="Importe konnten nicht geladen werden" />
      ) : !imports.data?.length ? (
        <p className="text-sm text-gray-500">Noch kein Import.</p>
      ) : (
        <div className="overflow-x-auto">
        <table className="w-full text-sm">
          <thead className="text-left text-xs uppercase tracking-wide text-gray-500">
            <tr>
              <th className="py-1 pr-3">Zeitpunkt</th>
              <th className="py-1 pr-3">Datei</th>
              <th className="py-1 pr-3">Benutzer</th>
              <th className="py-1 pr-3">Zeilen</th>
              <th className="py-1 pr-3">angelegt</th>
              <th className="py-1" />
            </tr>
          </thead>
          <tbody>
            {imports.data.map((i) => (
              <tr key={i.id} className="border-t border-gray-100">
                <td className="py-1.5 pr-3">{new Date(i.createdAt).toLocaleString('de-DE')}</td>
                <td className="py-1.5 pr-3">{i.fileName}</td>
                <td className="py-1.5 pr-3">{i.actor ?? '—'}</td>
                <td className="py-1.5 pr-3">
                  {i.rowCount} ({i.savedCount} gespeichert
                  {i.failedCount ? `, ${i.failedCount} fehlgeschlagen` : ''})
                </td>
                <td className="py-1.5 pr-3">{i.createdCount}</td>
                <td className="py-1.5 text-right">
                  {i.revokedAt ? (
                    <span className="text-xs text-gray-500">zurückgenommen {new Date(i.revokedAt).toLocaleString('de-DE')}</span>
                  ) : (
                    <button
                      type="button"
                      disabled={revoke.isPending || i.createdCount === 0 || confirming === i.id}
                      onClick={() => setConfirming(i.id)}
                      className="rounded-md border border-red-300 px-2.5 py-1 text-xs font-medium text-red-700 hover:bg-red-50 disabled:opacity-50"
                    >
                      {revoke.isPending && revoke.variables === i.id ? 'Löscht…' : 'Import zurücknehmen…'}
                    </button>
                  )}
                </td>
              </tr>
            ))}
          </tbody>
        </table>
        </div>
      )}
      {(() => {
        const pending = imports.data?.find((i) => i.id === confirming)
        return pending ? (
          <div className="mt-3">
            <ConfirmBar
              danger
              text={`Import „${pending.fileName}“ zurücknehmen? Die ${pending.createdCount} angelegten Datenpunkte werden aus dem Gebäudegraph gelöscht; Datenpunkte, die es vorher schon gab, bleiben.`}
              confirmLabel="Zurücknehmen"
              busyLabel="Löscht…"
              busy={revoke.isPending}
              onConfirm={() => revoke.mutate(pending.id)}
              onCancel={() => setConfirming(null)}
            />
          </div>
        ) : null
      })()}
      {revoke.error && <ErrorBox error={revoke.error} prefix="Zurücknehmen fehlgeschlagen" />}
      {revoke.data && (
        <p className="mt-2 text-sm text-gray-700">
          {revoke.data.removed} Datenpunkte gelöscht
          {revoke.data.alreadyGone ? `, ${revoke.data.alreadyGone} waren schon entfernt` : ''}
          {revoke.data.failed ? `, ${revoke.data.failed} fehlgeschlagen` : ''}.
        </p>
      )}
    </Section>
  )
}

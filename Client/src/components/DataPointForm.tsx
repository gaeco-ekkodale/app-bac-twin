// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

import { ReactNode, useEffect, useMemo, useState } from 'react'
import { keepPreviousData, useMutation, useQuery } from '@tanstack/react-query'
import { checkDataPoint, saveDataPoint } from '../api/bactwin'
import type { Catalog, CatalogEntry, DataPointContext, DataPointInput, Issue, SaveResult } from '../types'
import { BUTTON_OUTLINED, BUTTON, Disclosure, ErrorBox, Fields } from '../shared/ui'
import { useUseCase } from '../shared/useCase'
import { explainBas } from '../utils/bas'
import { entryLabel, issuesFor, list, listedPositions, mediumKind } from '../utils/catalog'
import { countIssues, issueTip } from '../utils/issues'
import { meaningOf, objectTypeLabel, placeName } from '../utils/labels'
import { BasExplained, BasLine } from './BasExplained'

type NumberKey = 'anlageNr' | 'teilanlageNr' | 'baugruppeNr' | 'aggregatNr' | 'betriebsmittelNr' | 'funktionNr' | 'deviceInstance' | 'objectInstance'
type TextKey = Exclude<keyof DataPointInput, NumberKey | 'ortsBlocks'>

// The form fields that show their own check results; the others (whole key, Orts-BAS as a whole) go
// to the list above the buttons.
const FIELD_KEYS = new Set([
  'gewerk', 'anlage', 'anlageNr', 'teilanlageNr', 'baugruppe', 'baugruppeNr', 'medium', 'position', 'aggregat', 'aggregatNr',
  'betriebsmittel', 'betriebsmittelNr', 'funktion', 'funktionNr', 'erweiterung', 'objectType', 'deviceInstance', 'objectInstance', 'objectTemplate',
])
const shownAtField = (i: Issue) => FIELD_KEYS.has(i.field) || /^ortsBlocks\.\d+$/.test(i.field)

/**
 * Edit form of one BACtwin data point (PBI 9830), in three steps: the place (Orts-BAS, prefilled from the
 * parent chain and reshaped by the user), the function (Funktions-BAS, only from the AMEV selection lists)
 * and the BACnet address. Every change is checked by the service (PBI 9831); next to the form the key
 * grows block by block and says what each block means. Saving is blocked while an error is open.
 */
export function DataPointForm({
  targetId,
  context,
  catalog,
  initial,
  editedNodeId,
  onSaved,
  onCancel,
}: {
  targetId: string
  context: DataPointContext
  catalog: Catalog
  initial: DataPointInput
  editedNodeId: string | null
  onSaved: (result: SaveResult, input: DataPointInput) => void
  onCancel: () => void
}) {
  const useCase = useUseCase()
  const spec = context.specification
  const place = placeName(context.location.target.classification, context.location.target.name)
  const [input, setInput] = useState<DataPointInput>(initial)
  const [debounced, setDebounced] = useState(input)

  useEffect(() => {
    const t = setTimeout(() => setDebounced(input), 250)
    return () => clearTimeout(t)
  }, [input])

  // The result keeps the input it was checked for, so that the explanation matches the composed key.
  const check = useQuery({
    queryKey: ['check', targetId, editedNodeId, debounced, useCase],
    queryFn: async () => ({ input: debounced, result: await checkDataPoint(useCase, targetId, debounced, editedNodeId) }),
    placeholderData: keepPreviousData,
    staleTime: 0,
  })

  const save = useMutation({
    mutationFn: () => saveDataPoint(useCase, targetId, input, editedNodeId),
    onSuccess: (result) => onSaved(result, input),
  })

  const checked = check.data?.result
  const fresh = !!check.data && check.data.input === input && !check.isPlaceholderData
  const issues = checked?.issues
  const errors = (issues ?? []).filter((i) => i.severity === 'Error')
  const warnings = (issues ?? []).filter((i) => i.severity === 'Warning')
  const general = (issues ?? []).filter((i) => !shownAtField(i))

  const set = <K extends keyof DataPointInput>(key: K, value: DataPointInput[K]) => setInput((p) => ({ ...p, [key]: value }))
  const setText = (key: TextKey) => (value: string) => set(key, value === '' ? null : value)
  const setNumber = (key: NumberKey) => (value: string) => set(key, value === '' ? null : Number(value))
  // A code and its number go together: choosing a code starts at number 1, clearing it clears the number.
  const setCode = (code: TextKey, nr: NumberKey) => (value: string) =>
    setInput((p) => ({ ...p, [code]: value || null, [nr]: value ? (p[nr] ?? 1) : null }))
  const setOrts = (i: number, value: string) =>
    setInput((p) => {
      const blocks = [...p.ortsBlocks]
      while (blocks.length <= i) blocks.push(null)
      blocks[i] = value === '' ? null : value
      return { ...p, ortsBlocks: blocks }
    })

  const medium = input.medium
  const kind = mediumKind(catalog, medium)
  const listed = listedPositions(catalog, medium)
  const positions = useMemo(() => {
    const all = list(catalog, 'bactwinPosition')
    const first = all.filter((p) => p.code === '~' || listed.includes(p.code))
    const rest = all.filter((p) => !first.includes(p))
    return { first, rest }
  }, [catalog, listed])
  const positionName = (code: string) => meaningOf(list(catalog, 'bactwinPosition').find((p) => p.code === code), code)
  const mediumName = medium ? meaningOf(list(catalog, 'bactwinMedium').find((m) => m.code === medium), medium) : ''
  const templates = list(catalog, 'bactwinObjectTemplate').filter((t) => !input.objectType || t.values.objectType === input.objectType)
  const media = list(catalog, 'bactwinMedium').filter((m) => m.values.kind !== 'pattern')

  const parts = useMemo(
    () =>
      check.data
        ? explainBas({
            input: check.data.input,
            catalog,
            funktionsBas: check.data.result.bas.funktionsBas,
            separator: spec.separator,
            ortsBlocks: spec.ortsBlocks,
            suggestions: context.ortsSuggestions,
            markAdjusted: true,
          })
        : [],
    [check.data, catalog, spec, context.ortsSuggestions],
  )

  const bas = checked?.bas
  const length = bas?.bas.length ?? 0
  const canSave = fresh && !errors.length && !save.isPending

  return (
    <form
      className="@container"
      onSubmit={(e) => {
        e.preventDefault()
        if (canSave) save.mutate()
      }}
    >
      <div className="grid gap-4 @3xl:grid-cols-[minmax(0,1fr)_21rem]">
        {/* The key next to the form (below it on narrow screens it comes first). */}
        <aside className="min-w-0 @3xl:sticky @3xl:top-4 @3xl:col-start-2 @3xl:row-start-1 @3xl:self-start">
          <div className="rounded-lg border border-primary/30 bg-white p-3 shadow-sm">
            <div className="flex items-baseline gap-2">
              <h3 className="text-xs font-semibold uppercase tracking-wide text-gray-500">Benutzeradressierungsschlüssel (BAS)</h3>
              <span
                className={`ml-auto shrink-0 font-mono text-xs ${length > spec.maxTotalLength ? 'text-red-600' : 'text-gray-500'}`}
                title={`Der BACnet-Objektname fasst höchstens ${spec.maxTotalLength} Zeichen.`}
              >
                {length}/{spec.maxTotalLength}
              </span>
            </div>
            <div className="mt-1 leading-snug" data-testid="bas-preview">
              <BasLine ortsBas={bas?.ortsBas ?? null} funktionsBas={bas?.funktionsBas ?? null} separator={spec.separator} className="text-base" />
            </div>
            <CheckStatus pending={!fresh} errors={errors.length} warnings={warnings.length} />
            {parts.length > 0 && (
              <div className="mt-3 border-t border-gray-100 pt-3">
                <p className="mb-2 text-xs text-gray-500">So liest sich der Schlüssel:</p>
                <BasExplained parts={parts} issues={issues} />
              </div>
            )}
            <p className="mt-3 text-[11px] leading-snug text-gray-500">
              Der BAS steht in der Automationsstation als BACnet-Objektname (Object_Name) und ist im Portfolio eindeutig.
            </p>
          </div>
        </aside>

        <div className="min-w-0 space-y-4 @3xl:col-start-1 @3xl:row-start-1">
          <Step
            n={1}
            title="Ort"
            subtitle="Orts-BAS"
            intro={
              <>
                Vorbelegt aus dem Gebäudegraph. Die Namen aus dem Gebäudemodell sind kein gültiger Schlüssel: hier an die
                Betreibervorgabe „{spec.name}“ anpassen, zusammen höchstens {spec.maxOrtsLength} Zeichen.
              </>
            }
          >
            {spec.ortsBlocks.map((block, i) => {
              const suggestion = context.ortsSuggestions[i]
              const value = input.ortsBlocks[i] ?? ''
              const fieldIssues = issuesFor(issues, `ortsBlocks.${i}`)
              const origin = suggestion?.source ? `Vorschlag aus dem Gebäudegraph (${suggestion.source})` : block.default ? `Vorgabewert ${block.default}` : 'frei einzutragen'
              return (
                <Field key={i} label={block.label} issues={fieldIssues} hint={`${origin} · ${block.fixedLength ? 'genau' : 'höchstens'} ${block.maxLength} Zeichen`}>
                  <div className="flex gap-2">
                    <input
                      className={inputClass(fieldIssues)}
                      value={value}
                      maxLength={block.maxLength + 4}
                      placeholder={block.fixedLength ? `genau ${block.maxLength} Zeichen` : `höchstens ${block.maxLength} Zeichen`}
                      onChange={(e) => setOrts(i, e.target.value)}
                      aria-label={block.label}
                    />
                    {suggestion?.value && suggestion.value !== value && (
                      <button
                        type="button"
                        className="shrink-0 rounded-md border border-gray-300 px-2 text-xs text-gray-600 hover:bg-gray-50"
                        onClick={() => setOrts(i, suggestion.value ?? '')}
                        title="Vorschlag aus dem Gebäudegraph wieder übernehmen"
                      >
                        ↺ {suggestion.value}
                      </button>
                    )}
                  </div>
                </Field>
              )
            })}
          </Step>

          <Step
            n={2}
            title="Funktion"
            subtitle="Funktions-BAS (BACtwin-BAS)"
            intro={
              <>
                Was der Datenpunkt ist, von der Anlage bis zur Funktion. Nur Kürzel aus den AMEV-Katalogen ({catalog.version}), jedes mit
                Klartext. Veraltete Kürzel sind markiert und gehen mit einer Warnung durch.
              </>
            }
          >
            <Field label="Gewerk" issues={issuesFor(issues, 'gewerk')} hint="Kostengruppe nach DIN 276, z. B. 480 Gebäudeautomation.">
              <CodeSelect
                entries={list(catalog, 'bactwinGewerk')}
                value={input.gewerk}
                onChange={setText('gewerk')}
                required
                issues={issuesFor(issues, 'gewerk')}
                label={(e) => `${spec.gewerkFormat === 'Vdi' ? e.values.vdi : spec.gewerkFormat === 'Letter' ? e.values.letter : e.code} – ${e.de ?? ''}`}
                aria="Gewerk"
              />
            </Field>
            <Field
              label="Anlage"
              issues={[...issuesFor(issues, 'anlage'), ...issuesFor(issues, 'anlageNr'), ...issuesFor(issues, 'teilanlageNr')]}
              hint={`Zu welcher Anlage der Datenpunkt gehört, mit Nummer${spec.teilanlagen ? ' und Teilanlage (00 = ganze Anlage)' : ''}.`}
            >
              <div className="flex flex-wrap gap-2">
                <CodeSelect entries={list(catalog, 'bactwinAnlage')} value={input.anlage} onChange={setCode('anlage', 'anlageNr')} required issues={issuesFor(issues, 'anlage')} aria="Anlage" />
                <NumberInput value={input.anlageNr} onChange={setNumber('anlageNr')} label="Nr." issues={issuesFor(issues, 'anlageNr')} />
                {spec.teilanlagen && <NumberInput value={input.teilanlageNr} onChange={setNumber('teilanlageNr')} label="Teilanlage" issues={issuesFor(issues, 'teilanlageNr')} />}
              </div>
            </Field>
            <CodeNumberRow label="Baugruppe" hint="Teil der Anlage, z. B. Temperierungseinheit. Optional." listKey="bactwinBaugruppe" code="baugruppe" nr="baugruppeNr" {...{ catalog, input, issues, setCode, setNumber }} />
            <Field
              label="Medium / Position"
              issues={[...issuesFor(issues, 'medium'), ...issuesFor(issues, 'position')]}
              hint={
                medium && kind === 'medium'
                  ? listed.length
                    ? `AMEV listet für ${mediumName}: ${listed.map(positionName).join(', ')}.`
                    : `AMEV listet für ${mediumName} keine Position.`
                  : 'Was fließt oder erfasst wird, und wo – z. B. Heizwasser im Vorlauf. Optional.'
              }
            >
              <div className="flex flex-wrap gap-2">
                <CodeSelect
                  entries={media}
                  value={input.medium}
                  onChange={(v) => setInput((p) => ({ ...p, medium: v || null, position: null }))}
                  issues={issuesFor(issues, 'medium')}
                  aria="Medium"
                />
                {kind === 'medium' && (
                  <select className={selectClass(issuesFor(issues, 'position'))} value={input.position ?? '~'} onChange={(e) => set('position', e.target.value)} aria-label="Position">
                    <optgroup label={`von AMEV für ${mediumName} gelistet`}>
                      {positions.first.map((p) => (
                        <option key={p.code} value={p.code}>{entryLabel(p)}</option>
                      ))}
                    </optgroup>
                    <optgroup label="weitere Positionen (mit Warnung)">
                      {positions.rest.map((p) => (
                        <option key={p.code} value={p.code}>{entryLabel(p)}</option>
                      ))}
                    </optgroup>
                  </select>
                )}
              </div>
            </Field>
            <CodeNumberRow label="Aggregat" hint="Das Gerät, z. B. Raumbediengerät oder Ventilator. Optional." listKey="bactwinAggregat" code="aggregat" nr="aggregatNr" {...{ catalog, input, issues, setCode, setNumber }} />
            <CodeNumberRow label="Betriebsmittel" hint="Bauelement oder Messgröße, z. B. Temperatur. Optional." listKey="bactwinBetriebsmittel" code="betriebsmittel" nr="betriebsmittelNr" {...{ catalog, input, issues, setCode, setNumber }} />
            <CodeNumberRow label="BM-Funktion" hint="Was der Datenpunkt liefert oder tut, z. B. Messwert, Rückmeldung, Sollwert." listKey="bactwinFunktion" code="funktion" nr="funktionNr" required {...{ catalog, input, issues, setCode, setNumber }} />
            <Field
              label="Erweiterung"
              issues={issuesFor(issues, 'erweiterung')}
              hint={`Nur für Zusatzobjekte: Datenaufzeichnung (TL), Meldung (EE), Zeitplan (ZP) – ${spec.extensionVariant === 'Separate' ? 'als eigener Block' : 'an die Funktion angehängt'}.`}
            >
              <CodeSelect entries={list(catalog, 'bactwinErweiterung')} value={input.erweiterung} onChange={setText('erweiterung')} issues={issuesFor(issues, 'erweiterung')} aria="Erweiterung" />
            </Field>
          </Step>

          <Step
            n={3}
            title="BACnet-Adresse"
            subtitle="Object_Identifier"
            intro="Damit spricht die Gebäudeleittechnik den Datenpunkt im Betrieb an. BACtwin speichert nur die Adresse, keine Messwerte."
          >
            <Field label="Objekttyp" issues={issuesFor(issues, 'objectType')}>
              <CodeSelect
                entries={list(catalog, 'bacnetObjectType')}
                value={input.objectType}
                onChange={(v) => setInput((p) => ({ ...p, objectType: v || null, objectTemplate: null }))}
                required
                issues={issuesFor(issues, 'objectType')}
                label={(e) => objectTypeLabel(e.code)}
                aria="Objekttyp"
              />
            </Field>
            <Field
              label="Automationsstation / Objekt"
              issues={[...issuesFor(issues, 'deviceInstance'), ...issuesFor(issues, 'objectInstance')]}
              hint="Device-Instanz der Automationsstation und Nummer des Objekts darin, je 0 bis 4194302."
            >
              <div className="flex flex-wrap gap-2">
                <NumberInput value={input.deviceInstance} onChange={setNumber('deviceInstance')} label="Device" wide issues={issuesFor(issues, 'deviceInstance')} />
                <NumberInput value={input.objectInstance} onChange={setNumber('objectInstance')} label="Instanz" wide issues={issuesFor(issues, 'objectInstance')} />
              </div>
            </Field>
            <Field label="Objekt-Template" issues={issuesFor(issues, 'objectTemplate')} hint="Vorlage aus der AMEV-Bibliothek 2, passend zum Objekttyp. Optional.">
              <CodeSelect entries={templates} value={input.objectTemplate} onChange={setText('objectTemplate')} issues={issuesFor(issues, 'objectTemplate')} aria="Objekt-Template" />
            </Field>
            <Field label="Beschreibung" issues={[]} hint="Klartext, steht als BACnet-Description in der Automationsstation.">
              <input className={inputClass([])} value={input.description ?? ''} onChange={(e) => setText('description')(e.target.value)} placeholder="z. B. Raumtemperatur Raum 1" aria-label="Beschreibung" />
            </Field>
            <Field label="BACnet-Endpunkt" issues={[]} hint="Nur ein Verweis auf die Anlage. Optional.">
              <input className={inputClass([])} value={input.endpoint ?? ''} onChange={(e) => setText('endpoint')(e.target.value)} placeholder="z. B. bacnet://192.168.10.20/438101" aria-label="BACnet-Endpunkt" />
            </Field>
          </Step>

          {general.length > 0 && (
            <div className="space-y-1 rounded-lg border border-gray-200 bg-white p-3 text-sm">
              {general.map((i, n) => (
                <IssueLine key={n} issue={i} />
              ))}
            </div>
          )}
          {save.error && <ErrorBox error={save.error} prefix="Speichern abgelehnt" />}

          <div className="flex flex-wrap items-center gap-3">
            <button type="submit" disabled={!canSave} className={BUTTON}>
              {save.isPending ? 'Speichert…' : editedNodeId ? 'Änderungen speichern' : `Speichern und mit ${place} verknüpfen`}
            </button>
            <button type="button" onClick={onCancel} className={BUTTON_OUTLINED}>
              Abbrechen
            </button>
            <span className="text-xs text-gray-500">
              {!fresh
                ? 'Eingaben werden geprüft…'
                : errors.length
                  ? `${countIssues(errors.length, 'Error')} – Speichern gesperrt`
                  : warnings.length
                    ? `${countIssues(warnings.length, 'Warning')} – Speichern möglich`
                    : 'Alle Prüfungen bestanden'}
            </span>
          </div>

          <Disclosure summary="Technische Details">
            <Fields
              rows={[
                ['Knoten-ID', <span className="font-mono text-xs">{checked?.nodeId ?? '—'}</span>],
                ['Betreibervorgabe', spec.name],
                ['AMEV-Katalog', catalog.version],
              ]}
            />
            <p className="mt-2 text-xs text-gray-500">
              Die Knoten-ID wird aus dem BAS berechnet. Gespeichert wird ein eigener Datenpunkt-Knoten mit einer Verknüpfung zu {place}; {place}{' '}
              selbst bleibt unverändert.
            </p>
          </Disclosure>
        </div>
      </div>
    </form>
  )
}

/** Where the checks stand: running, errors, warnings or passed. */
function CheckStatus({ pending, errors, warnings }: { pending: boolean; errors: number; warnings: number }) {
  const [tone, text] = pending
    ? ['bg-gray-100 text-gray-600', 'wird geprüft…']
    : errors
      ? ['bg-red-50 text-red-700', `✖ ${countIssues(errors, 'Error')} – Speichern gesperrt`]
      : warnings
        ? ['bg-amber-50 text-amber-800', `⚠ ${countIssues(warnings, 'Warning')} – Speichern möglich`]
        : ['bg-green-50 text-green-700', '✓ Alle Prüfungen bestanden']
  return (
    <p className={`mt-2 inline-block rounded px-2 py-0.5 text-xs font-medium ${tone}`} role="status">
      {text}
    </p>
  )
}

function Step({ n, title, subtitle, intro, children }: { n: number; title: string; subtitle: string; intro: ReactNode; children: ReactNode }) {
  return (
    <fieldset className="min-w-0 rounded-lg border border-gray-200 bg-white p-4 shadow-sm">
      <legend className="flex items-center gap-2 px-1 text-sm font-semibold text-gray-900">
        <span className="flex h-5 w-5 items-center justify-center rounded-full bg-primary text-[11px] text-white">{n}</span>
        {title}
        <span className="font-normal text-gray-500">· {subtitle}</span>
      </legend>
      <p className="-mt-1 mb-3 text-sm text-gray-500">{intro}</p>
      <div className="space-y-3">{children}</div>
    </fieldset>
  )
}

function IssueLine({ issue }: { issue: Issue }) {
  const tip = issueTip(issue)
  const error = issue.severity === 'Error'
  return (
    <p className={`text-xs ${error ? 'text-red-700' : 'text-amber-700'}`}>
      {error ? '✖' : '⚠'} {issue.message}
      {tip && <span className="block pl-3.5 text-gray-600">{tip}</span>}
    </p>
  )
}

function Field({ label, issues, hint, children }: { label: string; issues: Issue[]; hint?: string; children: ReactNode }) {
  return (
    <div className="grid grid-cols-1 items-start gap-x-3 gap-y-1 sm:grid-cols-[9rem_minmax(0,1fr)]">
      <span className="text-sm font-medium text-gray-700 sm:pt-1.5 sm:font-normal sm:text-gray-600">{label}</span>
      <div className="min-w-0">
        {children}
        {hint && !issues.length && <p className="mt-0.5 text-xs text-gray-500">{hint}</p>}
        {issues.length > 0 && (
          <div className="mt-0.5 space-y-0.5">
            {issues.map((i, n) => (
              <IssueLine key={n} issue={i} />
            ))}
          </div>
        )}
      </div>
    </div>
  )
}

const tone = (issues: Issue[]) =>
  issues.some((i) => i.severity === 'Error') ? 'border-red-400 bg-red-50' : issues.length ? 'border-amber-400 bg-amber-50' : 'border-gray-300 bg-white'
const inputClass = (issues: Issue[]) => `w-full min-w-0 rounded-md border px-2 py-1.5 font-mono text-sm ${tone(issues)}`
const selectClass = (issues: Issue[]) => `min-w-0 flex-1 basis-48 rounded-md border px-2 py-1.5 text-sm ${tone(issues)}`

function CodeSelect({
  entries,
  value,
  onChange,
  required,
  issues,
  label = entryLabel,
  aria,
}: {
  entries: CatalogEntry[]
  value: string | null
  onChange: (value: string) => void
  required?: boolean
  issues: Issue[]
  label?: (entry: CatalogEntry) => string
  aria: string
}) {
  return (
    <select className={selectClass(issues)} value={value ?? ''} onChange={(e) => onChange(e.target.value)} aria-label={aria}>
      <option value="">{required ? '– bitte wählen –' : '– nicht belegt –'}</option>
      {entries.map((e) => (
        <option key={e.code} value={e.code}>
          {label(e)}
        </option>
      ))}
    </select>
  )
}

function NumberInput({ value, onChange, label, issues, wide }: { value: number | null; onChange: (v: string) => void; label: string; issues: Issue[]; wide?: boolean }) {
  return (
    <label className="flex shrink-0 items-center gap-1.5 text-xs text-gray-500">
      {label}
      <input
        type="number"
        className={`${wide ? 'w-28' : 'w-16'} rounded-md border px-2 py-1.5 font-mono text-sm text-gray-900 ${tone(issues)}`}
        value={value ?? ''}
        onChange={(e) => onChange(e.target.value)}
      />
    </label>
  )
}

function CodeNumberRow({
  label,
  hint,
  listKey,
  code,
  nr,
  required,
  catalog,
  input,
  issues,
  setCode,
  setNumber,
}: {
  label: string
  hint: string
  listKey: string
  code: TextKey
  nr: NumberKey
  required?: boolean
  catalog: Catalog
  input: DataPointInput
  issues: Issue[] | undefined
  setCode: (code: TextKey, nr: NumberKey) => (value: string) => void
  setNumber: (key: NumberKey) => (value: string) => void
}) {
  const fieldIssues = [...issuesFor(issues, code), ...issuesFor(issues, nr)]
  return (
    <Field label={label} issues={fieldIssues} hint={hint}>
      <div className="flex flex-wrap gap-2">
        <CodeSelect entries={list(catalog, listKey)} value={input[code] as string | null} onChange={setCode(code, nr)} required={required} issues={issuesFor(issues, code)} aria={label} />
        <NumberInput value={input[nr]} onChange={setNumber(nr)} label="Nr." issues={issuesFor(issues, nr)} />
      </div>
    </Field>
  )
}

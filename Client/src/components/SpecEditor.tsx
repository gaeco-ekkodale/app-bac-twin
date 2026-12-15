// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

import { useState } from 'react'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { getMe, getSpecs, saveSpec } from '../api/bactwin'
import type { ExtensionVariant, GewerkFormat, OperatorSpecification, OrtsBlock, OrtsSource } from '../types'
import { BUTTON, ErrorBox, Section, Spinner } from '../shared/ui'
import { useUseCase } from '../shared/useCase'

const SOURCES: [OrtsSource, string][] = [
  ['BuildingCode', 'Gebäude-Code (IBPDI)'],
  ['StoreySpace', 'Geschoss + Raum'],
  ['Storey', 'Geschoss'],
  ['Space', 'Raum'],
  ['Portfolio', 'Portfolio'],
  ['Free', 'frei (Vorgabewert)'],
]

/**
 * Operator specification per portfolio (PBI 9829, AMEV library 3 sheet 27): the Orts-BAS blocks
 * and the syntax variants of the BACtwin-BAS. Drives the checks and the composition of the BAS.
 * Changing it needs the role admin of app-bac-twin (GET /api/me); without it the form is read-only.
 */
export function SpecEditor() {
  const queryClient = useQueryClient()
  const useCase = useUseCase()
  // The portfolios are those of the use case; the specifications themselves belong to the app.
  const specs = useQuery({ queryKey: ['specs', useCase], queryFn: () => getSpecs(useCase) })
  const me = useQuery({ queryKey: ['me'], queryFn: getMe })
  const canEdit = me.data?.canEditSpecs === true
  const [key, setKey] = useState<string>('default')
  const [draft, setDraft] = useState<OperatorSpecification | null>(null)

  // A new specification from the server (other portfolio, reloaded after a save) replaces the draft.
  const current = specs.data?.find((s) => s.portfolioKey === key)
  const [draftOf, setDraftOf] = useState(current)
  if (current !== draftOf) {
    setDraftOf(current)
    setDraft(current ? structuredClone(current.specification) : null)
  }

  const save = useMutation({
    mutationFn: () => saveSpec(useCase, key, draft!),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: ['specs'] })
      void queryClient.invalidateQueries({ queryKey: ['context'] })
      void queryClient.invalidateQueries({ queryKey: ['check'] })
    },
  })

  if (specs.isLoading) return <Spinner label="Betreibervorgaben werden geladen…" />
  if (specs.error) return <ErrorBox error={specs.error} prefix="Betreibervorgaben konnten nicht geladen werden" />
  if (!draft) return null

  const set = (patch: Partial<OperatorSpecification>) => setDraft({ ...draft, ...patch })
  const setBlock = (i: number, patch: Partial<OrtsBlock>) =>
    set({ ortsBlocks: draft.ortsBlocks.map((b, n) => (n === i ? { ...b, ...patch } : b)) })
  const example = draft.ortsBlocks.map((b) => 'x'.repeat(b.maxLength)).join(draft.separator)

  return (
    <div className="mx-auto max-w-5xl space-y-4 p-4">
      <div>
        <h2 className="text-lg font-semibold text-gray-900">Betreibervorgabe</h2>
        <p className="mt-1 max-w-3xl text-sm text-gray-600">
          Den Orts-BAS normiert AMEV nicht – jeder Betreiber legt ihn selbst fest. Hier steht, aus welchen Blöcken er besteht und welche
          Varianten des BACtwin-BAS gelten. Die Vorgabe gilt für alle Gebäude eines Portfolios; jede Prüfung im Formular und im Import
          richtet sich danach.
        </p>
      </div>
      <div className="flex flex-wrap items-center gap-3">
        <label className="flex items-center gap-2 text-sm">
          <span className="text-gray-600">Portfolio</span>
          <select className="rounded-md border border-gray-300 px-2 py-1.5 text-sm" value={key} onChange={(e) => setKey(e.target.value)}>
            {specs.data!.map((s) => (
              <option key={s.portfolioKey} value={s.portfolioKey}>
                {s.portfolioName ?? s.portfolioKey} {s.stored ? '' : '(erbt Standard)'}
              </option>
            ))}
          </select>
        </label>
        <span className="text-xs text-gray-500">Vorlage: AMEV-Bibliothek 3, Blatt 27 „Betreibervorgabe“</span>
      </div>

      {me.isSuccess && !canEdit && (
        <p className="rounded-md border border-gray-200 bg-gray-50 p-2 text-sm text-gray-600" role="status">
          Nur Ansicht: Die Betreibervorgabe ändern darf, wer die Rolle „admin“ von app-bac-twin hat.
        </p>
      )}

      <fieldset disabled={!canEdit} className="m-0 min-w-0 space-y-4 border-0 p-0">
        <Section title="Orts-BAS – Aufbau des Ortsteils" intro="Blöcke, Längen und erlaubte Zeichen; „Vorschlag aus“ sagt, woher das Formular den Wert aus dem Gebäudegraph vorschlägt (Blatt 27, Nr. 4–6).">
          <label className="mb-3 block text-sm">
            <span className="text-gray-600">Name der Vorgabe</span>
            <input className="mt-1 w-full rounded-md border border-gray-300 px-2 py-1.5 text-sm" value={draft.name} onChange={(e) => set({ name: e.target.value })} />
          </label>
          <div className="overflow-x-auto">
          <table className="w-full text-sm">
            <thead>
              <tr className="text-left text-xs text-gray-500">
                <th className="pb-1">Block</th>
                <th className="pb-1">Bezeichnung</th>
                <th className="pb-1">Länge</th>
                <th className="pb-1">exakt</th>
                <th className="pb-1">Zeichen</th>
                <th className="pb-1">Pflicht</th>
                <th className="pb-1">Vorschlag aus</th>
                <th className="pb-1">Vorgabewert</th>
                <th />
              </tr>
            </thead>
            <tbody>
              {draft.ortsBlocks.map((b, i) => (
                <tr key={i}>
                  <td className="pr-2 text-gray-500">{i + 1}</td>
                  <td className="pr-2"><input className="w-full rounded border px-1.5 py-1" value={b.label} onChange={(e) => setBlock(i, { label: e.target.value })} /></td>
                  <td className="pr-2"><input type="number" className="w-16 rounded border px-1.5 py-1" value={b.maxLength} onChange={(e) => setBlock(i, { maxLength: Number(e.target.value) })} /></td>
                  <td className="pr-2"><input type="checkbox" checked={b.fixedLength} onChange={(e) => setBlock(i, { fixedLength: e.target.checked })} /></td>
                  <td className="pr-2"><input className="w-28 rounded border px-1.5 py-1 font-mono" value={b.characters} onChange={(e) => setBlock(i, { characters: e.target.value })} /></td>
                  <td className="pr-2"><input type="checkbox" checked={b.required} onChange={(e) => setBlock(i, { required: e.target.checked })} /></td>
                  <td className="pr-2">
                    <select className="rounded border px-1.5 py-1" value={b.source} onChange={(e) => setBlock(i, { source: e.target.value as OrtsSource })}>
                      {SOURCES.map(([v, l]) => <option key={v} value={v}>{l}</option>)}
                    </select>
                  </td>
                  <td className="pr-2"><input className="w-24 rounded border px-1.5 py-1 font-mono" value={b.default ?? ''} onChange={(e) => setBlock(i, { default: e.target.value || null })} /></td>
                  <td>
                    {canEdit && (
                      <button type="button" className="text-xs text-red-600" title="Block entfernen" aria-label={`Block ${b.label} entfernen`} onClick={() => set({ ortsBlocks: draft.ortsBlocks.filter((_, n) => n !== i) })}>✕</button>
                    )}
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
          </div>
          <div className="mt-2 flex flex-wrap items-center gap-4 text-sm">
            {canEdit && (
              <button type="button" className="rounded border px-2 py-1 text-xs" onClick={() => set({ ortsBlocks: [...draft.ortsBlocks, { label: 'Block', maxLength: 4, fixedLength: false, characters: 'A-Za-z0-9', required: false, source: 'Free', default: null }] })}>
                + Block
              </button>
            )}
            <label className="flex items-center gap-1">max. Orts-BAS-Länge (inkl. Trenner)
              <input type="number" className="w-16 rounded border px-1.5 py-1" value={draft.maxOrtsLength} onChange={(e) => set({ maxOrtsLength: Number(e.target.value) })} />
            </label>
            <span className="font-mono text-xs text-gray-500">{example} ({example.length})</span>
          </div>
        </Section>

        <Section title="Funktions-BAS (BACtwin-BAS) – Varianten" intro="Wie das Gewerk geschrieben wird, ob Teilanlagen adressiert werden und wo die Erweiterung steht (Blatt 27, Nr. 8–14).">
          <div className="grid grid-cols-1 gap-3 text-sm md:grid-cols-2">
            <label className="flex items-center gap-2">Gewerk (Nr. 9)
              <select className="rounded border px-1.5 py-1" value={draft.gewerkFormat} onChange={(e) => set({ gewerkFormat: e.target.value as GewerkFormat })}>
                <option value="Numeric">Kostengruppe DIN 276 (480)</option>
                <option value="Vdi">VDI-Kürzel (GAA)</option>
                <option value="Letter">einstellig, gekürzt (A)</option>
              </select>
            </label>
            <label className="flex items-center gap-2">
              <input type="checkbox" checked={draft.teilanlagen} onChange={(e) => set({ teilanlagen: e.target.checked })} /> Teilanlagen adressieren (Nr. 10, RAR04°01)
            </label>
            <label className="flex items-center gap-2">Erweiterung (Nr. 12)
              <select className="rounded border px-1.5 py-1" value={draft.extensionVariant} onChange={(e) => set({ extensionVariant: e.target.value as ExtensionVariant })}>
                <option value="Separate">eigener Block (…_MW~01_TL)</option>
                <option value="Appended">angehängt (…_MW~01TL)</option>
              </select>
            </label>
            <label className="flex items-center gap-2">Nummerierung BM/Funktion (Nr. 13)
              <select className="rounded border px-1.5 py-1" value={draft.functionNumberDigits} onChange={(e) => set({ functionNumberDigits: Number(e.target.value) })}>
                <option value={2}>zweistellig (AMEV)</option>
                <option value={1}>einstellig (gekürzt)</option>
              </select>
            </label>
            <label className="flex items-center gap-2">max. Gesamtlänge Object_Name
              <input type="number" className="w-16 rounded border px-1.5 py-1" value={draft.maxTotalLength} onChange={(e) => set({ maxTotalLength: Number(e.target.value) })} />
            </label>
          </div>
        </Section>
      </fieldset>

      {canEdit && (
        <>
          {save.error && <ErrorBox error={save.error} prefix="Speichern fehlgeschlagen" />}
          {save.isSuccess && <p className="text-sm text-emerald-700">Betreibervorgabe gespeichert.</p>}
          <button type="button" onClick={() => save.mutate()} disabled={save.isPending} className={BUTTON}>
            {save.isPending ? 'Speichert…' : 'Betreibervorgabe speichern'}
          </button>
        </>
      )}
    </div>
  )
}

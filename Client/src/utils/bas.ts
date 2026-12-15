// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

import type { Catalog, DataPointInput, OrtsBlock, OrtsSuggestion } from '../types'
import { list } from './catalog'
import { meaningOf } from './labels'

/** One block of a BAS with what it means, for people who do not read BAS. */
export type BasPart = {
  /** Stable key: "orts.0" … for the Orts-BAS, the block name for the function blocks. */
  key: string
  group: 'orts' | 'funktion'
  /** Name of the block: "Montageort", "Anlage". */
  label: string
  /** The block as it stands in the BAS: "000001", "LTA01°00", "#####". */
  text: string
  /** Plain words: "Lüftungsanlage 1, Gesamtanlage"; empty when there is nothing to say. */
  meaning: string
  /** The long AMEV text, for a tooltip. */
  description?: string
  /** The block is left out (##### / ###, or an empty Orts-BAS block). */
  unused: boolean
  /** The form fields the block is made of, to show their check results at the block. */
  fields: string[]
}

type FunctionBlock = { key: string; label: string; list: string; code: keyof DataPointInput; nr?: keyof DataPointInput; fields: string[] }

const FUNCTION_BLOCKS: FunctionBlock[] = [
  { key: 'gewerk', label: 'Gewerk', list: 'bactwinGewerk', code: 'gewerk', fields: ['gewerk'] },
  { key: 'anlage', label: 'Anlage', list: 'bactwinAnlage', code: 'anlage', nr: 'anlageNr', fields: ['anlage', 'anlageNr', 'teilanlageNr'] },
  { key: 'baugruppe', label: 'Baugruppe', list: 'bactwinBaugruppe', code: 'baugruppe', nr: 'baugruppeNr', fields: ['baugruppe', 'baugruppeNr'] },
  { key: 'medium', label: 'Medium / Position', list: 'bactwinMedium', code: 'medium', fields: ['medium', 'position'] },
  { key: 'aggregat', label: 'Aggregat', list: 'bactwinAggregat', code: 'aggregat', nr: 'aggregatNr', fields: ['aggregat', 'aggregatNr'] },
  { key: 'betriebsmittel', label: 'Betriebsmittel', list: 'bactwinBetriebsmittel', code: 'betriebsmittel', nr: 'betriebsmittelNr', fields: ['betriebsmittel', 'betriebsmittelNr'] },
  { key: 'funktion', label: 'BM-Funktion', list: 'bactwinFunktion', code: 'funktion', nr: 'funktionNr', fields: ['funktion', 'funktionNr'] },
]

const EXTENSION: FunctionBlock = { key: 'erweiterung', label: 'Erweiterung', list: 'bactwinErweiterung', code: 'erweiterung', fields: ['erweiterung'] }

const pad = (n: number | null | undefined, digits = 2) => (n === null || n === undefined ? '#'.repeat(digits) : String(n).padStart(digits, '0'))

/** A block as the service composes it, for when its composed BAS is not at hand. */
function composeBlock(block: FunctionBlock, input: DataPointInput, catalog: Catalog | undefined): string {
  const code = input[block.code] as string | null
  if (block.key === 'gewerk') return code ?? '###'
  if (block.key === 'medium') {
    if (!code) return '###'
    const kind = list(catalog, 'bactwinMedium').find((m) => m.code === code)?.values.kind
    return kind === 'medium' || (!kind && code.length === 2) ? code + (input.position ?? '~') : code
  }
  const nr = block.nr ? (input[block.nr] as number | null) : null
  const cell = code === null && nr === null ? '#####' : `${code ?? '###'}${pad(nr)}`
  return block.key === 'anlage' && input.teilanlageNr !== null ? `${cell}°${pad(input.teilanlageNr)}` : cell
}

function functionMeaning(block: FunctionBlock, input: DataPointInput, catalog: Catalog | undefined): { meaning: string; description?: string } {
  const code = input[block.code] as string | null
  if (!code) return { meaning: '' }
  const entry = list(catalog, block.list).find((e) => e.code === code)
  let meaning = meaningOf(entry, code)
  const nr = block.nr ? (input[block.nr] as number | null) : null
  if (nr !== null) meaning += ` ${nr}`
  if (block.key === 'anlage' && input.teilanlageNr !== null)
    meaning += input.teilanlageNr === 0 ? ', Gesamtanlage' : `, Teilanlage ${input.teilanlageNr}`
  if (block.key === 'medium' && input.position && input.position !== '~') {
    const position = list(catalog, 'bactwinPosition').find((p) => p.code === input.position)
    meaning += `, ${meaningOf(position, input.position)}`
  }
  return { meaning, description: entry?.de ?? undefined }
}

/**
 * Splits a BAS into its blocks and says what each block means: the Orts-BAS blocks of the operator
 * specification, then the function blocks of AMEV BACtwin (library 1, sheet 2). The text of a block is
 * taken from the composed BAS of the service (`funktionsBas`), so it reads exactly as in the key; the
 * meaning comes from the form values and the AMEV catalog.
 */
export function explainBas({
  input,
  catalog,
  funktionsBas,
  separator = '_',
  ortsBlocks,
  suggestions,
  markAdjusted = false,
}: {
  input: DataPointInput
  catalog: Catalog | undefined
  /** The function part as the service composed it; without it the blocks are composed here. */
  funktionsBas?: string | null
  separator?: string
  /** The Orts-BAS blocks of the operator specification, for their names; without it "Ort 1" … */
  ortsBlocks?: OrtsBlock[]
  /** The proposal from the graph: a block equal to it says where its value came from. */
  suggestions?: OrtsSuggestion[]
  /** In the form: a block that differs from the proposal is marked as adjusted. */
  markAdjusted?: boolean
}): BasPart[] {
  const parts: BasPart[] = []

  const ortsCount = Math.max(ortsBlocks?.length ?? 0, input.ortsBlocks.length)
  for (let i = 0; i < ortsCount; i++) {
    const value = input.ortsBlocks[i] ?? ''
    const label = ortsBlocks?.[i]?.label ?? `Ort ${i + 1}`
    // Without a specification an empty block says nothing; with one it is a gap in the key.
    if (!value && !ortsBlocks) continue
    const suggestion = suggestions?.[i]
    const meaning = !value
      ? 'leer'
      : suggestion?.value === value
        ? (suggestion.source ?? 'Vorgabewert des Betreibers')
        : markAdjusted && suggestion
          ? 'angepasst'
          : ''
    parts.push({ key: `orts.${i}`, group: 'orts', label, text: value || '—', meaning, unused: !value, fields: [`ortsBlocks.${i}`] })
  }

  const tokens = funktionsBas ? funktionsBas.split(separator) : []
  // 7 blocks, or 8 with the extension as its own block; anything else: compose the blocks here.
  const composed = tokens.length === 7 || tokens.length === 8
  FUNCTION_BLOCKS.forEach((block, i) => {
    const text = composed ? tokens[i] : composeBlock(block, input, catalog)
    const { meaning, description } = functionMeaning(block, input, catalog)
    parts.push({ key: block.key, group: 'funktion', label: block.label, text, meaning, description, unused: !meaning, fields: block.fields })
  })

  if (input.erweiterung) {
    const { meaning, description } = functionMeaning(EXTENSION, input, catalog)
    parts.push({ key: EXTENSION.key, group: 'funktion', label: EXTENSION.label, text: input.erweiterung, meaning, description, unused: false, fields: EXTENSION.fields })
  }
  return parts
}

/** The function blocks in words, as AMEV writes its descriptions: "Lüftungsanlage 1, Gesamtanlage · Ventilator 1 · …". */
export const basInWords = (parts: BasPart[]) =>
  parts
    .filter((p) => p.group === 'funktion' && !p.unused && p.key !== 'gewerk')
    .map((p) => p.meaning)
    .join(' · ')

/**
 * A name for a data point: its BACnet description, else what it does: "Messwert Temperatur – Raumbediengerät".
 */
export function dataPointTitle(input: DataPointInput, catalog: Catalog | undefined): string {
  if (input.description?.trim()) return input.description.trim()
  const word = (key: string, code: string | null) => (code ? meaningOf(list(catalog, key).find((e) => e.code === code), code) : '')
  const what = [word('bactwinFunktion', input.funktion), word('bactwinBetriebsmittel', input.betriebsmittel)].filter(Boolean).join(' ')
  const where = word('bactwinAggregat', input.aggregat)
  return [what, where].filter(Boolean).join(' – ') || 'BACnet-Datenpunkt'
}

/** The function part of a stored BAS: the BAS without its Orts-BAS and the separator after it. */
export function functionPart(bas: string | null, ortsBas: string | null): { funktionsBas: string; separator: string } {
  const key = bas ?? ''
  const orts = ortsBas ?? ''
  if (orts && key.startsWith(orts) && key.length > orts.length)
    return { funktionsBas: key.slice(orts.length + 1), separator: key[orts.length] }
  return { funktionsBas: key, separator: '_' }
}

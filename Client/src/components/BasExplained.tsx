// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

import type { Issue } from '../types'
import type { BasPart } from '../utils/bas'

const GROUPS = [
  { group: 'orts', title: 'Ort', note: 'Orts-BAS · Vorgabe des Betreibers', color: 'text-teal-700' },
  { group: 'funktion', title: 'Funktion', note: 'Funktions-BAS · AMEV BACtwin', color: 'text-primary' },
] as const

/** The complete key in one line: Orts-BAS and Funktions-BAS in their colours. */
export function BasLine({ ortsBas, funktionsBas, separator = '_', className = 'text-sm' }: { ortsBas: string | null; funktionsBas: string | null; separator?: string; className?: string }) {
  if (!ortsBas && !funktionsBas) return <span className={`font-mono text-gray-400 ${className}`}>…</span>
  return (
    <span className={`font-mono [overflow-wrap:anywhere] ${className}`}>
      {ortsBas && <span className="text-teal-700">{ortsBas}</span>}
      {ortsBas && funktionsBas && <span className="text-gray-400">{separator}</span>}
      {funktionsBas && <span className="text-primary">{funktionsBas}</span>}
    </span>
  )
}

/**
 * The key block by block with what each block means ("LTA01°00 – Lüftungsanlage 1, Gesamtanlage"), so
 * that people who never read a BAS can follow it. With `issues` a block shows the result of its check.
 */
export function BasExplained({ parts, issues }: { parts: BasPart[]; issues?: Issue[] }) {
  return (
    <div className="space-y-3">
      {GROUPS.map(({ group, title, note, color }) => {
        const own = parts.filter((p) => p.group === group)
        if (!own.length) return null
        return (
          <div key={group}>
            <h4 className="mb-1 text-[11px] font-semibold uppercase tracking-wide text-gray-500">
              {title} <span className="font-normal normal-case tracking-normal">· {note}</span>
            </h4>
            <ol className="space-y-0.5">
              {own.map((part) => (
                <PartRow key={part.key} part={part} color={color} issues={(issues ?? []).filter((i) => part.fields.includes(i.field))} />
              ))}
            </ol>
          </div>
        )
      })}
    </div>
  )
}

function PartRow({ part, color, issues }: { part: BasPart; color: string; issues: Issue[] }) {
  const error = issues.some((i) => i.severity === 'Error')
  const tone = error ? 'bg-red-50 ring-1 ring-red-200' : issues.length ? 'bg-amber-50 ring-1 ring-amber-200' : ''
  const main = part.unused ? (part.group === 'orts' ? 'nicht ausgefüllt' : 'nicht belegt') : part.meaning || part.label
  const showLabel = main !== part.label
  return (
    <li className={`grid grid-cols-[6.5rem_minmax(0,1fr)] items-baseline gap-x-3 rounded px-1.5 py-0.5 ${tone}`} title={part.description}>
      <code className={`font-mono text-sm [overflow-wrap:anywhere] ${part.unused ? 'text-gray-400' : color}`}>{part.text}</code>
      <span className="min-w-0 leading-tight">
        <span className={`block text-sm ${part.unused ? 'text-gray-400' : 'text-gray-900'}`}>{main}</span>
        {(showLabel || issues.length > 0) && (
          <span className="block text-[11px] text-gray-500">
            {showLabel ? part.label : ''}
            {issues.length > 0 && (
              <span className={error ? 'text-red-700' : 'text-amber-700'}>
                {showLabel ? ' · ' : ''}
                {error ? '✖ prüfen' : '⚠ Warnung'}
              </span>
            )}
          </span>
        )}
      </span>
    </li>
  )
}

// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

import { ReactNode } from 'react'
import { friendlyError } from '../utils/errors'
import { dataPointCount } from '../utils/labels'

/**
 * The buttons of every gaeco module: flat, rounded, in sentence case. Contained in the host's primary colour
 * for the main action, outlined for the others.
 */
export const BUTTON = 'inline-flex min-h-9 items-center justify-center gap-1.5 rounded-lg border border-transparent bg-primary px-3 text-sm font-semibold text-white hover:brightness-90 disabled:cursor-default disabled:opacity-50'
export const BUTTON_OUTLINED = 'inline-flex min-h-9 items-center justify-center gap-1.5 rounded-lg border border-[#D5DAE3] bg-white px-3 text-sm font-semibold text-gray-900 hover:border-[#9AA3B2] hover:bg-[#F8F9FB] disabled:cursor-default disabled:opacity-50'
export const BUTTON_DANGER = 'inline-flex min-h-9 items-center justify-center gap-1.5 rounded-lg border border-transparent bg-red-600 px-3 text-sm font-semibold text-white hover:bg-red-700 disabled:cursor-default disabled:opacity-50'

/** Small badge with the number of BACnet data points linked to a building object. */
export function DataPointBadge({ count, title }: { count: number; title?: string }) {
  return (
    <span
      title={title ?? `${dataPointCount(count)} verknüpft`}
      className="ml-auto shrink-0 whitespace-nowrap rounded bg-primary/10 px-1.5 py-0.5 text-[10px] font-semibold tracking-wide text-primary"
    >
      {dataPointCount(count)}
    </span>
  )
}

export function Hint({ children }: { children: ReactNode }) {
  return <div className="p-4 text-sm text-gray-500">{children}</div>
}

/** A failed request in plain words; what the service said is under "Technische Details". */
export function ErrorBox({ error, prefix }: { error: unknown; prefix?: string }) {
  const { message, detail } = friendlyError(error)
  return (
    <div className="m-3 rounded-md border border-red-200 bg-red-50 p-3 text-sm text-red-800" role="alert">
      <p>
        {prefix ? `${prefix}: ` : ''}
        {message}
      </p>
      {detail && (
        <div className="mt-1 text-xs">
          <Disclosure summary="Technische Details">
            <p className="font-mono [overflow-wrap:anywhere]">{detail}</p>
          </Disclosure>
        </div>
      )}
    </div>
  )
}

export function Spinner({ label = 'Lädt…' }: { label?: string }) {
  return (
    <div className="flex items-center gap-2 p-4 text-sm text-gray-500" role="status">
      <span className="h-4 w-4 animate-spin rounded-full border-2 border-gray-300 border-t-primary" />
      {label}
    </div>
  )
}

export function Section({ title, intro, children, actions }: { title: string; intro?: ReactNode; children: ReactNode; actions?: ReactNode }) {
  return (
    <section className="rounded-lg border border-gray-200 bg-white shadow-sm">
      <header className="flex flex-wrap items-center gap-2 border-b border-gray-100 px-4 py-2.5">
        <h2 className="text-sm font-semibold text-gray-800">{title}</h2>
        <div className="ml-auto flex items-center gap-2">{actions}</div>
        {intro && <p className="w-full text-sm text-gray-500">{intro}</p>}
      </header>
      <div className="p-4">{children}</div>
    </section>
  )
}

/** Label/value rows; on narrow screens the label sits above its value. */
export function Fields({ rows }: { rows: [string, ReactNode][] }) {
  return (
    <dl className="grid grid-cols-1 gap-x-4 gap-y-1.5 text-sm sm:grid-cols-[minmax(7rem,max-content)_minmax(0,1fr)]">
      {rows.map(([label, value]) => (
        <div key={label} className="contents">
          <dt className="text-gray-500">{label}</dt>
          <dd className="mb-1 text-gray-900 [overflow-wrap:anywhere] sm:mb-0">{value ?? '—'}</dd>
        </div>
      ))}
    </dl>
  )
}

/** Collapsed extra content ("Technische Details"), closed by default. */
export function Disclosure({ summary, children, defaultOpen = false }: { summary: string; children: ReactNode; defaultOpen?: boolean }) {
  return (
    <details className="group text-sm" open={defaultOpen || undefined}>
      <summary className="flex cursor-pointer list-none items-center gap-1 text-gray-500 hover:text-gray-800 [&::-webkit-details-marker]:hidden">
        <span className="inline-block w-3 transition-transform group-open:rotate-90">▸</span>
        {summary}
      </summary>
      <div className="mt-2 pl-4">{children}</div>
    </details>
  )
}

const NOTICE_TONES = {
  progress: 'border-primary/30 bg-primary/5 text-primary',
  success: 'border-green-200 bg-green-50 text-green-900',
  warning: 'border-amber-200 bg-amber-50 text-amber-900',
}

/** A line of feedback about what just happened, with an optional action next to it. */
export function Notice({ tone, children, action }: { tone: keyof typeof NOTICE_TONES; children: ReactNode; action?: ReactNode }) {
  return (
    <div className={`flex flex-wrap items-center gap-x-3 gap-y-2 rounded-md border px-3 py-2 text-sm ${NOTICE_TONES[tone]}`} role="status">
      {tone === 'progress' && <span className="h-3.5 w-3.5 shrink-0 animate-spin rounded-full border-2 border-primary/30 border-t-primary" />}
      {tone === 'success' && <span aria-hidden="true">✓</span>}
      <span className="min-w-0 flex-1">{children}</span>
      {action}
    </div>
  )
}

/**
 * An inline question before an irreversible step, in place of window.confirm: the text, "Abbrechen"
 * (focused, also Escape) and the action.
 */
export function ConfirmBar({
  text,
  confirmLabel,
  busyLabel,
  busy = false,
  danger = false,
  onConfirm,
  onCancel,
}: {
  text: ReactNode
  confirmLabel: string
  busyLabel?: string
  busy?: boolean
  danger?: boolean
  onConfirm: () => void
  onCancel: () => void
}) {
  return (
    <div
      className={`flex flex-wrap items-center gap-2 rounded-md border px-3 py-2 text-sm ${danger ? 'border-red-200 bg-red-50 text-red-900' : 'border-primary/30 bg-primary/5 text-gray-900'}`}
      role="alertdialog"
      aria-label={confirmLabel}
      onKeyDown={(e) => {
        if (e.key === 'Escape' && !busy) onCancel()
      }}
    >
      <span className="min-w-0 flex-1">{text}</span>
      <button type="button" autoFocus onClick={onCancel} disabled={busy} className={BUTTON_OUTLINED}>
        Abbrechen
      </button>
      <button type="button" onClick={onConfirm} disabled={busy} className={danger ? BUTTON_DANGER : BUTTON}>
        {busy ? (busyLabel ?? confirmLabel) : confirmLabel}
      </button>
    </div>
  )
}

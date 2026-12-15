// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

import type { UseCase } from '../types'
import { nameOfUseCase } from '../utils/labels'

/**
 * The use case BACtwin works in, among those assigned to it (GET /api/usecases). With one assigned it is
 * shown, not chosen.
 */
export function UseCasePicker({
  useCases,
  loading,
  failed,
  selectedId,
  onSelect,
}: {
  useCases: UseCase[]
  loading: boolean
  failed: boolean
  selectedId: string | null
  onSelect: (id: string | null) => void
}) {
  if (useCases.length === 1)
    return (
      <span className="flex items-center gap-2 text-sm">
        <span className="text-gray-600">Use Case</span>
        <span className="font-medium text-gray-900">{nameOfUseCase(useCases[0])}</span>
      </span>
    )

  return (
    <label className="flex items-center gap-2 text-sm">
      <span className="text-gray-600">Use Case</span>
      <select
        className="min-w-48 rounded-md border border-gray-300 bg-white px-2 py-1.5 text-sm disabled:bg-gray-50"
        value={selectedId ?? ''}
        disabled={loading || failed || useCases.length === 0}
        onChange={(e) => onSelect(e.target.value || null)}
        aria-label="Use Case auswählen"
      >
        <option value="">
          {loading ? 'Lädt…' : failed ? 'Use Cases konnten nicht geladen werden' : useCases.length === 0 ? 'Kein Use Case zugeordnet' : '– Use Case wählen –'}
        </option>
        {useCases.map((u) => (
          <option key={u.id} value={u.id}>
            {nameOfUseCase(u)}
          </option>
        ))}
      </select>
    </label>
  )
}

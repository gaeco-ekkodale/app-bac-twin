// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

import { useQuery } from '@tanstack/react-query'
import { getBuildings } from '../api/bactwin'
import { useUseCase } from '../shared/useCase'

/** Building selection (GET /api/buildings) in the use case; buildings with an IFC model first. */
export function BuildingPicker({
  selectedId,
  onSelect,
}: {
  selectedId: string | null
  onSelect: (id: string | null) => void
}) {
  const useCase = useUseCase()
  const { data, isLoading, error } = useQuery({ queryKey: ['buildings', useCase], queryFn: () => getBuildings(useCase) })
  const withModel = (data ?? []).filter((b) => b.hasModel)
  const without = (data ?? []).filter((b) => !b.hasModel)
  const label = (b: { name: string | null; buildingCode: string | null }) =>
    `${b.name ?? '(ohne Namen)'}${b.buildingCode ? ` · Code ${b.buildingCode}` : ''}`

  return (
    <label className="flex items-center gap-2 text-sm">
      <span className="text-gray-600">Gebäude</span>
      <select
        className="min-w-64 rounded-md border border-gray-300 bg-white px-2 py-1.5 text-sm disabled:bg-gray-50"
        value={selectedId ?? ''}
        disabled={isLoading || !!error}
        onChange={(e) => onSelect(e.target.value || null)}
        aria-label="Gebäude auswählen"
      >
        <option value="">
          {isLoading ? 'Lädt…' : error ? 'Gebäude konnten nicht geladen werden' : '– Gebäude wählen –'}
        </option>
        {withModel.length > 0 && (
          <optgroup label="Mit IFC-Modell">
            {withModel.map((b) => (
              <option key={b.id} value={b.id}>
                {label(b)}
              </option>
            ))}
          </optgroup>
        )}
        {without.length > 0 && (
          <optgroup label="Ohne IFC-Modell">
            {without.map((b) => (
              <option key={b.id} value={b.id}>
                {label(b)}
              </option>
            ))}
          </optgroup>
        )}
      </select>
    </label>
  )
}

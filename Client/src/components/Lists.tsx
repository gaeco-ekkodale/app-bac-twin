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
import { getBuildingDataPoints, searchElements } from '../api/bactwin'
import { ErrorBox, Hint, Spinner } from '../shared/ui'
import { useUseCase } from '../shared/useCase'
import { bacnetAddress, placeName } from '../utils/labels'
import { ElementRow } from './StructureTree'

/** Search by name, class or IFC GlobalId (GET /api/elements/search). */
export function SearchResults({
  buildingId,
  query,
  selectedId,
  onSelect,
}: {
  buildingId: string
  query: string
  selectedId: string | null
  onSelect: (id: string) => void
}) {
  const useCase = useUseCase()
  const { data, isLoading, error } = useQuery({
    queryKey: ['search', buildingId, query, useCase],
    queryFn: () => searchElements(useCase, buildingId, query),
  })

  if (isLoading) return <Spinner label="Suche…" />
  if (error) return <ErrorBox error={error} prefix="Suche fehlgeschlagen" />
  if (!data?.length) return <Hint>Keine Bauteile zu „{query}“ gefunden. Gesucht wird in Name, IFC-Klasse (z. B. IfcDoor) und GlobalId.</Hint>

  return (
    <ul className="py-1 text-sm" role="tree" aria-label="Suchergebnisse">
      {data.map((el) => (
        <ElementRow
          key={el.id}
          element={{ ...el, dataPointIds: Array.from({ length: el.dataPointCount }, (_, i) => String(i)) }}
          selected={el.id === selectedId}
          onSelect={onSelect}
          subtitle={[el.storeyName, el.spaceName].filter(Boolean).join(' / ') || undefined}
        />
      ))}
    </ul>
  )
}

/** Every data point of the building (GET /api/buildings/{id}/datapoints). */
export function BuildingDataPointList({
  buildingId,
  selectedId,
  onSelect,
}: {
  buildingId: string
  selectedId: string | null
  onSelect: (targetId: string) => void
}) {
  const useCase = useUseCase()
  const { data, isLoading, error } = useQuery({
    queryKey: ['buildingDataPoints', buildingId, useCase],
    queryFn: () => getBuildingDataPoints(useCase, buildingId),
  })

  if (isLoading) return <Spinner label="Datenpunkte werden geladen…" />
  if (error) return <ErrorBox error={error} prefix="Datenpunkte konnten nicht geladen werden" />
  if (!data?.length) return <Hint>In diesem Gebäude ist noch kein BACnet-Datenpunkt verknüpft. In der Struktur einen Ort wählen und den ersten anlegen.</Hint>

  return (
    <ul className="divide-y divide-gray-100 text-sm">
      {data.map((d) => (
        <li key={d.nodeId}>
          <button
            type="button"
            onClick={() => onSelect(d.targetId)}
            className={`w-full px-3 py-1.5 text-left ${d.targetId === selectedId ? 'bg-primary/10' : 'hover:bg-gray-100'}`}
          >
            <span className="block text-sm text-gray-900">{d.description || d.bas}</span>
            {d.description && <span className="block break-all font-mono text-[11px] text-gray-500">{d.bas}</span>}
            <span className="block text-xs text-gray-500">
              {[
                placeName(d.targetClassification, d.targetName),
                d.targetClassification !== 'IfcBuildingStorey' && d.storeyName && placeName('IfcBuildingStorey', d.storeyName),
                d.targetClassification !== 'IfcSpace' && d.spaceName && placeName('IfcSpace', d.spaceName),
                bacnetAddress({ objectType: d.objectType, objectInstance: d.objectInstance, deviceInstance: d.deviceInstance }),
              ]
                .filter(Boolean)
                .join(' · ')}
            </span>
          </button>
        </li>
      ))}
    </ul>
  )
}

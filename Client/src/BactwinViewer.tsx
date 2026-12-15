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
import { getCatalog, getContext, getDataPoint, getUseCases } from './api/bactwin'
import { ApiError } from './api/client'
import { DataPointCard } from './components/DataPointCard'
import { useRefetchOnGraphProgress } from './features/progress/useRefetchOnGraphProgress'
import { PluginShell } from './shared/PluginShell'
import { ErrorBox, Spinner } from './shared/ui'
import type { DataPointView, OperatorSpecification } from './types'
import type { ViewerProps } from './types/plugin'
import { dataPointCount, placeName } from './utils/labels'
import './index.css'

const DATA_POINT = 'https://gaeco.ekkodale.com/ontology/mont#BACtwinDataPoint'

/**
 * The viewer "BACnet" in the PluginHost's viewer bar: the BACnet data points of the selected building
 * object, or the selected data point, read-only, in the use case of the selection. Registered by the labels
 * of the container bac-twin-viewer; the host renders it with a token of the client app-bac-twin.
 */
export default function BactwinViewer({ selection }: Partial<ViewerProps>) {
  const nodeId = selection?.nodeId ?? null
  return (
    <PluginShell>
      <div className="flex min-h-0 flex-1 flex-col overflow-y-auto">
        {nodeId ? (
          <DataPointsOfNode nodeId={nodeId} classificationIdentifier={selection?.classification} useCaseId={selection?.useCaseId} />
        ) : (
          <p className="p-4 text-sm text-gray-500">Ein Gebäude, ein Geschoss, einen Raum oder ein Bauteil wählen, um seine BACnet-Datenpunkte zu sehen.</p>
        )}
      </div>
    </PluginShell>
  )
}

type Loaded = { dataPoints: DataPointView[]; place: string | null; spec?: OperatorSpecification }

/** The node in the first of the use cases that knows it. */
async function load(nodeId: string, isDataPoint: boolean, useCases: string[]): Promise<Loaded> {
  for (const useCase of useCases) {
    try {
      if (isDataPoint) return { dataPoints: [await getDataPoint(useCase, nodeId)], place: null }
      const context = await getContext(useCase, nodeId)
      const target = context.location.target
      return { dataPoints: context.dataPoints, place: placeName(target.classification, target.name), spec: context.specification }
    } catch (e) {
      // 404: unknown node; 422: a node that cannot carry data points (e.g. a portfolio building).
      if (e instanceof ApiError && (e.status === 404 || e.status === 422)) continue
      throw e
    }
  }
  return { dataPoints: [], place: null }
}

function DataPointsOfNode({ nodeId, classificationIdentifier, useCaseId }: { nodeId: string; classificationIdentifier?: string; useCaseId?: string }) {
  const isDataPoint = classificationIdentifier === DATA_POINT
  const catalog = useQuery({ queryKey: ['catalog'], queryFn: getCatalog, staleTime: Infinity })
  const useCases = useQuery({ queryKey: ['useCases'], queryFn: getUseCases })
  const assigned = (useCases.data?.useCases ?? []).map((u) => u.id)
  // The selection's use case, if BACtwin has it; a selection without one is looked up in every use case of BACtwin.
  const searched = useCaseId ? assigned.filter((id) => id === useCaseId) : assigned
  const points = useQuery({
    queryKey: ['viewer', nodeId, isDataPoint, searched.join(',')],
    queryFn: () => load(nodeId, isDataPoint, searched),
    enabled: !!useCases.data,
  })
  // A data point saved in the app shows up here once the graph has it, without reselecting the object.
  useRefetchOnGraphProgress([['viewer'], ['useCases']])

  if (useCases.isLoading || points.isLoading) return <Spinner label="BACnet-Datenpunkte werden geladen…" />
  if (useCases.error) return <ErrorBox error={useCases.error} prefix="Use Cases konnten nicht geladen werden" />
  if (points.error) return <ErrorBox error={points.error} prefix="BACnet-Datenpunkte konnten nicht geladen werden" />
  if (!searched.length)
    return (
      <p className="p-4 text-sm text-gray-500">
        {useCaseId ? 'Der Use Case der Auswahl ist BACtwin nicht zugeordnet.' : 'BACtwin ist noch kein Use Case zugeordnet.'}
      </p>
    )

  const { dataPoints = [], place, spec } = points.data ?? {}
  if (!dataPoints.length)
    return (
      <div className="p-4 text-sm text-gray-500">
        <p>Mit {place ?? 'diesem Objekt'} ist noch kein BACnet-Datenpunkt verknüpft.</p>
        <p className="mt-1">Datenpunkte werden in der App „BACtwin“ angelegt.</p>
      </div>
    )

  return (
    <div className="space-y-4 p-3">
      {place && (
        <p className="px-1 text-sm text-gray-600">
          {dataPointCount(dataPoints.length)} an {place}
        </p>
      )}
      {dataPoints.map((d) => (
        <DataPointCard key={d.nodeId} dataPoint={d} catalog={catalog.data} spec={spec} />
      ))}
    </div>
  )
}

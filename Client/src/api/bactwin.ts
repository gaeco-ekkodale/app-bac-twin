// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

import type {
  Building,
  BuildingDataPoint,
  BuildingTree,
  Catalog,
  DataPointContext,
  DataPointInput,
  DataPointView,
  ElementHit,
  ImportListItem,
  ImportOptions,
  ImportResult,
  Me,
  OperatorSpecification,
  PortfolioSpec,
  RemoveResult,
  RevokeResult,
  SaveResult,
  UseCases,
  ValidationResult,
} from '../types'
import { api } from './client'

const enc = encodeURIComponent

// Every function about the graph takes the use case it works in first (see shared/useCase.ts).

export const getUseCases = (): Promise<UseCases> => api().get('/api/usecases')

export const getBuildings = (useCase: string): Promise<Building[]> => api(useCase).get('/api/buildings')

export const getBuildingTree = (useCase: string, buildingId: string): Promise<BuildingTree> =>
  api(useCase).get(`/api/buildings/${enc(buildingId)}/tree`)

export const getBuildingDataPoints = (useCase: string, buildingId: string): Promise<BuildingDataPoint[]> =>
  api(useCase).get(`/api/buildings/${enc(buildingId)}/datapoints`)

export const searchElements = (useCase: string, buildingId: string, q: string): Promise<ElementHit[]> =>
  api(useCase).get(`/api/elements/search?buildingId=${enc(buildingId)}&q=${enc(q)}`)

export const getCatalog = (): Promise<Catalog> => api().get('/api/catalog')

export const getContext = (useCase: string, targetId: string): Promise<DataPointContext> =>
  api(useCase).get(`/api/targets/${enc(targetId)}/datapoints`)

export const checkDataPoint = (useCase: string, targetId: string, input: DataPointInput, editedNodeId: string | null): Promise<ValidationResult> =>
  api(useCase).post(`/api/targets/${enc(targetId)}/datapoints/check`, { input, editedNodeId })

export const saveDataPoint = (useCase: string, targetId: string, input: DataPointInput, editedNodeId: string | null): Promise<SaveResult> =>
  api(useCase).post(`/api/targets/${enc(targetId)}/datapoints`, { input, editedNodeId })

export const removeDataPoint = (useCase: string, targetId: string, nodeId: string): Promise<RemoveResult> =>
  api(useCase).delete(`/api/targets/${enc(targetId)}/datapoints/${enc(nodeId)}`)

export const getDataPoint = (useCase: string, nodeId: string): Promise<DataPointView> => api(useCase).get(`/api/datapoints/${enc(nodeId)}`)

export const getSpecs = (useCase: string): Promise<PortfolioSpec[]> => api(useCase).get('/api/specs')

export const getMe = (): Promise<Me> => api().get('/api/me')

export const saveSpec = (useCase: string, portfolioKey: string, specification: OperatorSpecification): Promise<OperatorSpecification> =>
  api(useCase).put(`/api/specs/${enc(portfolioKey)}`, specification)

/** Preview (apply = false) or import of an AKS list into a building of the use case. */
export function runImport(useCase: string, buildingId: string, file: File, options: ImportOptions, apply: boolean): Promise<ImportResult> {
  const form = new FormData()
  form.append('file', file)
  form.append('deviceInstance', String(options.deviceInstance))
  form.append('instanceStart', String(options.instanceStart))
  form.append('sourceFromFile', String(options.sourceFromFile))
  form.append('placeMap', JSON.stringify(options.placeMap))
  form.append('apply', String(apply))
  return api(useCase).postForm(`/api/buildings/${enc(buildingId)}/import`, form)
}

export const getImports = (useCase: string, buildingId: string): Promise<ImportListItem[]> =>
  api(useCase).get(`/api/imports?buildingId=${enc(buildingId)}`)

export const revokeImport = (useCase: string, importId: string): Promise<RevokeResult> => api(useCase).delete(`/api/imports/${enc(importId)}`)

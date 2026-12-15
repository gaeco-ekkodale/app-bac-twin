// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

// Shapes of the BACtwin service API (Server/README.md). The service writes camelCase JSON.

export interface Building {
  id: string
  name: string | null
  buildingCode: string | null
  classificationIdentifier: string
  classification: string
  hasModel: boolean
  ifcBuildings: { id: string; name: string | null; ifcGlobalId: string | null }[]
}

export interface TreeElement {
  id: string
  name: string | null
  classificationIdentifier: string
  classification: string
  ifcGlobalId: string | null
  dataPointIds: string[]
}

export interface TreeSpace {
  id: string
  name: string | null
  ifcGlobalId: string | null
  dataPointIds: string[]
  elements: TreeElement[]
}

export interface TreeStorey {
  id: string
  name: string | null
  ifcGlobalId: string | null
  dataPointIds: string[]
  spaces: TreeSpace[]
  elements: TreeElement[]
}

export interface BuildingTree {
  id: string
  name: string | null
  classificationIdentifier: string
  dataPointIds: string[]
  ifcBuildings: { id: string; name: string | null; ifcGlobalId: string | null; dataPointIds: string[] }[]
  storeys: TreeStorey[]
}

/** A building object a data point can be linked to (IfcBuilding, storey, space or element). */
export interface Target {
  id: string
  name: string | null
  kind: 'Gebäude' | 'Geschoss' | 'Raum' | 'Bauteil'
  classification: string
  /** The guideline classification identifier (IRI). */
  classificationIdentifier?: string
}

export interface ElementHit extends TreeElement {
  dataPointCount: number
  storeyName: string | null
  spaceName: string | null
}

export interface BuildingDataPoint {
  nodeId: string
  bas: string | null
  objectType: string | null
  deviceInstance: string | null
  objectInstance: string | null
  description: string | null
  targetId: string
  targetName: string | null
  targetClassification: string
  storeyName: string | null
  spaceName: string | null
}

// ---------------------------------------------------------------------------
// Catalog
// ---------------------------------------------------------------------------

export interface CatalogEntry {
  code: string
  de: string | null
  en: string | null
  status: string | null
  amevUuid: string | null
  values: Record<string, string>
}

export interface CatalogList {
  key: string
  iri: string
  name: string
  items: CatalogEntry[]
}

export interface Catalog {
  version: string
  lists: CatalogList[]
  combinations: CatalogEntry[]
}

// ---------------------------------------------------------------------------
// Operator specification
// ---------------------------------------------------------------------------

export type OrtsSource = 'Free' | 'Portfolio' | 'BuildingCode' | 'StoreySpace' | 'Storey' | 'Space'
export type GewerkFormat = 'Numeric' | 'Vdi' | 'Letter'
export type ExtensionVariant = 'Separate' | 'Appended'

export interface OrtsBlock {
  label: string
  maxLength: number
  fixedLength: boolean
  characters: string
  required: boolean
  source: OrtsSource
  default: string | null
}

export interface OperatorSpecification {
  portfolioKey: string
  name: string
  ortsBlocks: OrtsBlock[]
  separator: string
  maxOrtsLength: number
  gewerkFormat: GewerkFormat
  teilanlagen: boolean
  extensionVariant: ExtensionVariant
  functionNumberDigits: number
  maxTotalLength: number
}

export interface PortfolioSpec {
  portfolioKey: string
  portfolioName: string | null
  stored: boolean
  specification: OperatorSpecification
}

/** GET /api/me: what the signed-in user may do. */
/** A use case assigned to BACtwin; name null while the service does not know it yet. */
export interface UseCase {
  id: string
  name: string | null
}

/** The use cases assigned to BACtwin; listed: the list is complete. */
export interface UseCases {
  listed: boolean
  useCases: UseCase[]
}

export interface Me {
  /** Role admin of app-bac-twin: may change the operator specifications. */
  canEditSpecs: boolean
}

// ---------------------------------------------------------------------------
// Data points
// ---------------------------------------------------------------------------

export interface DataPointInput {
  ortsBlocks: (string | null)[]
  gewerk: string | null
  anlage: string | null
  anlageNr: number | null
  teilanlageNr: number | null
  baugruppe: string | null
  baugruppeNr: number | null
  medium: string | null
  position: string | null
  aggregat: string | null
  aggregatNr: number | null
  betriebsmittel: string | null
  betriebsmittelNr: number | null
  funktion: string | null
  funktionNr: number | null
  erweiterung: string | null
  objectType: string | null
  deviceInstance: number | null
  objectInstance: number | null
  objectTemplate: string | null
  description: string | null
  endpoint: string | null
}

export interface LocationNode {
  id: string
  classificationIdentifier: string
  classification: string
  name: string | null
}

export interface LocationChain {
  target: LocationNode
  portfolio: LocationNode | null
  portfolioName: string | null
  building: LocationNode | null
  buildingCode: string | null
  ifcBuilding: LocationNode | null
  storey: LocationNode | null
  space: LocationNode | null
  element: LocationNode | null
  portfolioKey: string
}

export interface OrtsSuggestion {
  label: string
  source: string | null
  value: string | null
}

export interface DataPointView {
  nodeId: string
  bas: string | null
  ortsBas: string | null
  input: DataPointInput
  targetIds: string[]
  version: string | null
}

export interface DataPointContext {
  location: LocationChain
  specification: OperatorSpecification
  ortsSuggestions: OrtsSuggestion[]
  dataPoints: DataPointView[]
}

export type Severity = 'Error' | 'Warning'

export interface Issue {
  field: string
  severity: Severity
  code: string
  message: string
}

export interface ValidationResult {
  bas: { ortsBas: string; funktionsBas: string; bas: string }
  nodeId: string
  issues: Issue[]
  hasErrors: boolean
}

export interface SaveResult {
  status: 'created' | 'updated' | 'replaced' | 'unchanged'
  nodeId: string
  previousNodeId: string | null
  bas: string
  eventCount: number
  warnings: Issue[]
  /** The change batch sent; null when nothing changed. */
  batchId: string | null
}

export interface RemoveResult {
  status: 'removed'
  nodeId: string
  nodeDeleted: boolean
  eventCount: number
  batchId: string | null
}

// ---------------------------------------------------------------------------
// Mass import (AKS list)
// ---------------------------------------------------------------------------

export type PlaceMatch = 'Manual' | 'Space' | 'Storey' | 'Building' | 'None'

export interface ImportPlace {
  key: string
  storey: string | null
  room: string | null
  description: string | null
  rows: number
  targetId: string | null
  targetName: string | null
  targetClassification: string | null
  match: PlaceMatch
}

export interface ImportTarget {
  id: string
  name: string | null
  classificationIdentifier: string
  classification: string
  storey: string | null
}

export type ImportRowStatus = 'new' | 'existing' | 'error' | 'created' | 'updated' | 'replaced' | 'unchanged' | 'failed'

export interface ImportRow {
  row: number
  sourceBas: string | null
  placeKey: string
  targetId: string | null
  bas: string | null
  nodeId: string | null
  existingNodeId: string | null
  status: ImportRowStatus
  input: DataPointInput
  issues: Issue[]
}

export interface ImportSummary {
  rows: number
  ready: number
  withWarnings: number
  withErrors: number
  saved: number
  failed: number
}

export interface ImportResult {
  importId: string | null
  batchId: string | null
  fileName: string
  sheet: string
  applied: boolean
  summary: ImportSummary
  places: ImportPlace[]
  targets: ImportTarget[]
  rows: ImportRow[]
}

export interface ImportOptions {
  deviceInstance: number
  instanceStart: number
  sourceFromFile: boolean
  placeMap: Record<string, string>
}

export interface ImportListItem {
  id: string
  buildingId: string
  fileName: string
  rowCount: number
  savedCount: number
  failedCount: number
  createdCount: number
  actor: string | null
  createdAt: string
  revokedAt: string | null
}

export interface RevokeResult {
  importId: string
  removed: number
  alreadyGone: number
  failed: number
  batchId: string | null
}

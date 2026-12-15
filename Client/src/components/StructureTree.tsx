// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

import { ReactNode, useState } from 'react'
import type { BuildingTree, TreeElement } from '../types'
import { DataPointBadge, Hint } from '../shared/ui'
import { className, dataPointCount, elementName } from '../utils/labels'

const sumElements = (elements: TreeElement[]) => elements.reduce((n, e) => n + e.dataPointIds.length, 0)

/**
 * Building -> storey -> space -> element (GET /api/buildings/{id}/tree). Every level can be selected:
 * a data point hangs at the IFC building, a storey, a space (room automation) or an element.
 * Storeys and spaces show the data points of everything below them, like the AAS check-in tree.
 */
export function StructureTree({
  tree,
  selectedId,
  onSelect,
  onlyWithDataPoints,
}: {
  tree: BuildingTree
  selectedId: string | null
  onSelect: (id: string) => void
  onlyWithDataPoints: boolean
}) {
  const keep = (elements: TreeElement[]) => (onlyWithDataPoints ? elements.filter((e) => e.dataPointIds.length) : elements)
  const storeys = tree.storeys
    .map((s) => {
      const spaces = s.spaces.map((sp) => ({
        ...sp,
        elements: keep(sp.elements),
        total: sp.dataPointIds.length + sumElements(sp.elements),
      }))
      return {
        ...s,
        elements: keep(s.elements),
        spaces: spaces.filter((sp) => !onlyWithDataPoints || sp.total),
        total: s.dataPointIds.length + sumElements(s.elements) + spaces.reduce((n, sp) => n + sp.total, 0),
      }
    })
    .filter((s) => !onlyWithDataPoints || s.total)

  if (!tree.ifcBuildings.length) {
    return <Hint>Für dieses Gebäude ist kein IFC-Modell im Graph. Datenpunkte brauchen ein IFC-Gebäude, -Geschoss, -Raum oder -Bauteil.</Hint>
  }

  return (
    <ul className="py-1 text-sm" role="tree" aria-label="Gebäudestruktur">
      {tree.ifcBuildings.map((b) => (
        <Row
          key={b.id}
          id={b.id}
          label={b.name ?? 'IFC-Gebäude'}
          kind="Gebäude"
          count={b.dataPointIds.length}
          selected={selectedId === b.id}
          onSelect={onSelect}
        />
      ))}
      {storeys.map((storey) => (
        <Branch
          key={storey.id}
          id={storey.id}
          label={storey.name ?? 'Geschoss'}
          kind="Geschoss"
          count={storey.total}
          own={storey.dataPointIds.length}
          selected={selectedId === storey.id}
          onSelect={onSelect}
          defaultOpen={onlyWithDataPoints || storeys.length === 1}
          depth={0}
        >
          {storey.spaces.map((space) => (
            <Branch
              key={space.id}
              id={space.id}
              label={`Raum ${space.name ?? ''}`}
              kind="Raum"
              count={space.total}
              own={space.dataPointIds.length}
              selected={selectedId === space.id}
              onSelect={onSelect}
              defaultOpen={onlyWithDataPoints}
              depth={1}
            >
              {space.elements.map((el) => (
                <ElementRow key={el.id} element={el} selected={el.id === selectedId} onSelect={onSelect} depth={2} />
              ))}
            </Branch>
          ))}
          {storey.elements.map((el) => (
            <ElementRow key={el.id} element={el} selected={el.id === selectedId} onSelect={onSelect} depth={1} />
          ))}
        </Branch>
      ))}
    </ul>
  )
}

function Row({
  id,
  label,
  kind,
  count,
  own = count,
  selected,
  onSelect,
  depth = 0,
  toggle,
}: {
  id: string
  label: string
  kind: string
  count: number
  // Data points hanging at the node itself; count includes those below it.
  own?: number
  selected: boolean
  onSelect: (id: string) => void
  depth?: number
  toggle?: ReactNode
}) {
  return (
    <li role="treeitem" aria-selected={selected}>
      <div
        className={`flex w-full items-center gap-1 pr-2 ${selected ? 'bg-primary/10 text-primary' : 'hover:bg-gray-100'}`}
        style={{ paddingLeft: `${0.5 + depth * 1}rem` }}
      >
        {toggle ?? <span className="w-4" />}
        <button type="button" onClick={() => onSelect(id)} className="flex min-w-0 flex-1 items-center gap-1.5 py-1 text-left" title={`${kind}: ${label}`}>
          <span className="rounded bg-gray-100 px-1 text-[10px] uppercase text-gray-500">{kind}</span>
          <span className={`truncate ${depth === 0 ? 'font-medium' : ''}`}>{label}</span>
          {count > 0 && (
            <DataPointBadge
              count={count}
              title={own === count ? undefined : `${dataPointCount(count)}, davon ${own} direkt am ${kind}, ${count - own} darunter`}
            />
          )}
        </button>
      </div>
    </li>
  )
}

function Branch({
  children,
  defaultOpen,
  ...row
}: {
  id: string
  label: string
  kind: string
  count: number
  own: number
  selected: boolean
  onSelect: (id: string) => void
  depth: number
  defaultOpen: boolean
  children: ReactNode
}) {
  const [open, setOpen] = useState(defaultOpen)
  return (
    <>
      <Row
        {...row}
        toggle={
          <button type="button" onClick={() => setOpen(!open)} className="w-4 text-gray-400" aria-label={open ? 'zuklappen' : 'aufklappen'}>
            {open ? '▾' : '▸'}
          </button>
        }
      />
      {open && (
        <li role="none">
          <ul role="group">{children}</ul>
        </li>
      )}
    </>
  )
}

export function ElementRow({
  element,
  selected,
  onSelect,
  depth = 0,
  subtitle,
}: {
  element: TreeElement
  selected: boolean
  onSelect: (id: string) => void
  depth?: number
  subtitle?: string
}) {
  return (
    <li role="treeitem" aria-selected={selected}>
      <button
        type="button"
        onClick={() => onSelect(element.id)}
        className={`flex w-full items-center gap-2 py-1 pr-2 text-left ${selected ? 'bg-primary/10 text-primary' : 'hover:bg-gray-100'}`}
        style={{ paddingLeft: `${1.75 + depth * 1}rem` }}
        title={[element.name, element.ifcGlobalId && `IFC GlobalId ${element.ifcGlobalId}`].filter(Boolean).join(' · ')}
      >
        <span className="min-w-0 flex-1">
          <span className="block truncate">{elementName(element.name) || className(element.classification)}</span>
          <span className="block truncate text-xs text-gray-500">
            {className(element.classification)}
            {subtitle ? ` · ${subtitle}` : ''}
          </span>
        </span>
        {element.dataPointIds.length > 0 && <DataPointBadge count={element.dataPointIds.length} />}
      </button>
    </li>
  )
}

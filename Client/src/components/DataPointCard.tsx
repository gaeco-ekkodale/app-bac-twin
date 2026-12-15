// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

import type { Catalog, DataPointView, OperatorSpecification } from '../types'
import { Disclosure, Fields } from '../shared/ui'
import { dataPointTitle, explainBas, functionPart } from '../utils/bas'
import { list } from '../utils/catalog'
import { bacnetAddress, bacnetAddressShort } from '../utils/labels'
import { BasExplained, BasLine } from './BasExplained'

/**
 * Read-only card of one data point, content first: what it is and its BACnet address, then the key with
 * the meaning of each block; template code, endpoint, version and node id under "Technische Details".
 */
export function DataPointCard({ dataPoint, catalog, spec }: { dataPoint: DataPointView; catalog: Catalog | undefined; spec?: OperatorSpecification }) {
  const input = dataPoint.input
  const { funktionsBas, separator } = functionPart(dataPoint.bas, dataPoint.ortsBas)
  const parts = explainBas({ input, catalog, funktionsBas, separator, ortsBlocks: spec?.ortsBlocks })
  const template = list(catalog, 'bactwinObjectTemplate').find((t) => t.code === input.objectTemplate)

  return (
    <section className="rounded-lg border border-gray-200 bg-white shadow-sm">
      <header className="px-4 pt-3">
        <h3 className="font-semibold text-gray-900">{dataPointTitle(input, catalog)}</h3>
        <p className="text-sm text-gray-500">{bacnetAddress(input)}</p>
        {template?.de && <p className="text-sm text-gray-500">Vorlage: {template.de}</p>}
      </header>
      <div className="space-y-3 px-4 py-3">
        <div>
          <p className="text-[11px] font-semibold uppercase tracking-wide text-gray-500">Benutzeradressierungsschlüssel (BAS)</p>
          <BasLine ortsBas={dataPoint.ortsBas} funktionsBas={funktionsBas} separator={separator} />
        </div>
        <BasExplained parts={parts} />
        <Disclosure summary="Technische Details">
          <Fields
            rows={[
              ['BACnet-Adresse', <span className="font-mono text-xs">{bacnetAddressShort(input)}</span>],
              ['Objekt-Template', input.objectTemplate ?? '—'],
              ['BACnet-Endpunkt', input.endpoint ?? '—'],
              ['Katalog', dataPoint.version ?? '—'],
              ['Knoten-ID', <span className="font-mono text-xs">{dataPoint.nodeId}</span>],
            ]}
          />
        </Disclosure>
      </div>
    </section>
  )
}

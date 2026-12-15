// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

import { useQueryClient, type QueryKey } from '@tanstack/react-query'
import { useRef } from 'react'
import { apiUrl } from '../../api/client'
import { useProgressHub, type StreamProgress } from './useProgressHub'

const isBusy = (p: StreamProgress) => p.pending > 0 || p.rereading || p.retrying

/**
 * Refetches the given queries whenever the server has read new changes of the building graph or the use
 * cases assigned to BACtwin changed, like the app's progress snackbar does, without showing anything. For
 * the viewer, which has its own query cache: a data point saved in the app then appears in the viewer bar
 * without reselecting the object.
 */
export function useRefetchOnGraphProgress(queryKeys: QueryKey[]) {
  const queryClient = useQueryClient()
  const seen = useRef<StreamProgress | undefined>(undefined)

  useProgressHub(apiUrl('/hubs/progress'), (streams) => {
    const graph = streams.find((s) => s.source === 'graph')
    if (!graph) return
    const previous = seen.current
    seen.current = graph
    const unchanged = previous && !isBusy(previous) && previous.applied === graph.applied && previous.subjectId === graph.subjectId
    if (isBusy(graph) || !previous || unchanged) return
    for (const queryKey of queryKeys) void queryClient.invalidateQueries({ queryKey })
  })
}

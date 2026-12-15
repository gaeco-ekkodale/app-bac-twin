// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

import { describe, expect, it } from 'vitest'
import { ApiError } from '../api/client'
import type { Issue } from '../types'
import { friendlyError } from './errors'
import { countIssues, issueTip } from './issues'

const issue = (field: string, code: string, severity: Issue['severity'] = 'Error'): Issue => ({ field, code, severity, message: 'm' })

describe('issue tips', () => {
  it('says how to fix a check result', () => {
    expect(issueTip(issue('ortsBlocks.1', 'characters'))).toContain('000001 statt EG.01')
    expect(issueTip(issue('baugruppe', 'deprecated', 'Warning'))).toContain('Speichern ist trotzdem möglich')
    expect(issueTip(issue('ortsBlocks.2', 'length'))).toContain('führenden Nullen')
    expect(issueTip(issue('bas', 'length'))).toContain('Orts-BAS kürzen')
    expect(issueTip(issue('bas', 'duplicate'))).toContain('im Portfolio nur einmal')
    expect(issueTip(issue('objectInstance', 'duplicate'))).toBe('Eine freie Objekt-Instanz wählen.')
    expect(issueTip(issue('gewerk', 'required'))).toBeNull()
  })

  it('counts errors and warnings', () => {
    expect(countIssues(1, 'Error')).toBe('1 Fehler')
    expect(countIssues(1, 'Warning')).toBe('1 Warnung')
    expect(countIssues(2, 'Warning')).toBe('2 Warnungen')
  })
})

describe('friendly errors', () => {
  it('shows the German checks of the service as they are', () => {
    expect(friendlyError(new ApiError(422, { detail: 'Datenpunkte hängen am IFC-Gebäude.' }))).toEqual({ message: 'Datenpunkte hängen am IFC-Gebäude.', detail: null })
  })

  it('puts internals behind the details', () => {
    const notFound = friendlyError(new ApiError(404, { detail: '3f2c… ist im Use Case 2-Building nicht bekannt.' }))
    expect(notFound.message).toBe('Das Objekt ist im Gebäudegraph nicht (mehr) bekannt.')
    expect(notFound.detail).toBe('HTTP 404 – 3f2c… ist im Use Case 2-Building nicht bekannt.')
    expect(friendlyError(new ApiError(500, undefined))).toEqual({
      message: 'Der BACtwin-Dienst hat einen Fehler gemeldet. Bitte gleich noch einmal versuchen.',
      detail: 'HTTP 500',
    })
    expect(friendlyError(new ApiError(401, 'expired')).message).toContain('Anmeldung ist abgelaufen')
  })

  it('tells when the service cannot be reached', () => {
    expect(friendlyError(new TypeError('Failed to fetch'))).toEqual({
      message: 'Der BACtwin-Dienst ist nicht erreichbar. Bitte die Verbindung prüfen.',
      detail: 'Failed to fetch',
    })
    expect(friendlyError(new TypeError('x is undefined')).message).toBe('x is undefined')
    expect(friendlyError('plain')).toEqual({ message: 'plain', detail: null })
  })
})

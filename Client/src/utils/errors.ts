// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

import { ApiError } from '../api/client'

/** An error as the user reads it, and what the service or the browser said, for "Technische Details". */
export type FriendlyError = { message: string; detail: string | null }

/**
 * Turns a failed request into a sentence for people. Checks of the service (400, 422) speak German
 * already and are shown as they are; everything else gets a plain sentence, the original text goes
 * to the details.
 */
export function friendlyError(error: unknown): FriendlyError {
  const raw = error instanceof Error ? error.message : String(error)
  if (error instanceof ApiError) {
    const detail = `HTTP ${error.status}${raw && raw !== `HTTP ${error.status}` ? ` – ${raw}` : ''}`
    if (error.status === 400 || error.status === 422) return { message: raw, detail: null }
    if (error.status === 401) return { message: 'Die Anmeldung ist abgelaufen. Bitte die Seite neu laden.', detail }
    if (error.status === 403) return { message: 'Für diese Aktion fehlt die Berechtigung in BACtwin.', detail }
    if (error.status === 404) return { message: 'Das Objekt ist im Gebäudegraph nicht (mehr) bekannt.', detail }
    if (error.status >= 500) return { message: 'Der BACtwin-Dienst hat einen Fehler gemeldet. Bitte gleich noch einmal versuchen.', detail }
    return { message: raw, detail: null }
  }
  // fetch() rejects with a TypeError when the service cannot be reached at all (Chrome, Firefox, Safari).
  if (error instanceof TypeError && /fetch|network|load failed/i.test(raw))
    return { message: 'Der BACtwin-Dienst ist nicht erreichbar. Bitte die Verbindung prüfen.', detail: raw }
  return { message: raw, detail: null }
}

// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

import type { Issue } from '../types'

/**
 * What to do about a check result of the form, in addition to the service's message, which says what is
 * wrong. Keyed by the issue code of the service; null when the message says it all.
 */
export function issueTip(issue: Issue): string | null {
  const orts = issue.field.startsWith('ortsBlocks')
  switch (issue.code) {
    case 'characters':
      return 'Nur Buchstaben und Ziffern, ohne Punkt, Leerzeichen oder Bindestrich – z. B. 000001 statt EG.01.'
    case 'separator':
      return 'Unterstrich und ° trennen die Blöcke des BAS und dürfen in einem Block nicht vorkommen.'
    case 'length':
      return orts
        ? 'Den Wert kürzen oder auf die vorgegebene Länge bringen, z. B. mit führenden Nullen.'
        : 'Den Orts-BAS kürzen: Der BACnet-Objektname hat nur begrenzt Platz.'
    case 'deprecated':
      return 'Speichern ist trotzdem möglich. AMEV empfiehlt, ein aktuelles Kürzel zu wählen.'
    case 'placeholder':
      return 'Speichern ist möglich. Den Platzhalter später durch das richtige Kürzel ersetzen.'
    case 'unlisted':
      return 'Speichern ist möglich. Die Kombination ist erlaubt, steht aber nicht in der AMEV-Liste.'
    case 'location':
      return 'Prüfen, ob der Schlüssel zum ausgewählten Gebäude gehört.'
    case 'duplicate':
      return issue.field === 'bas'
        ? 'Eine andere Nummer wählen, z. B. die nächste freie – jeder BAS darf im Portfolio nur einmal vorkommen.'
        : 'Eine freie Objekt-Instanz wählen.'
    case 'extension':
      return 'Den Objekttyp passend zur Erweiterung wählen oder die Erweiterung entfernen.'
    case 'objectType':
      return 'Ein Objekt-Template zum gewählten Objekttyp wählen.'
    default:
      return null
  }
}

/** "1 Fehler", "2 Warnungen". */
export const countIssues = (n: number, severity: Issue['severity']) =>
  severity === 'Error' ? `${n} Fehler` : `${n} Warnung${n === 1 ? '' : 'en'}`

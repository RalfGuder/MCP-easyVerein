# User Story 073: delete_invoice und delete_contact_details – Rückmeldung entspricht dem Zustand

> **GitHub Issue:** [#167 – delete_invoice meldet Fehler, obwohl der Beleg gelöscht wurde](https://github.com/RalfGuder/MCP-easyVerein/issues/167)
> **Spec:** `features/US-0073-delete-fehlerbehandlung/spec.md` (Vertrag für die Software Factory)
> **Abhängig von:** –

## User Story

**Als** Kassenwart, der per MCP einen Beleg-Entwurf löscht,
**möchte ich** eine Rückmeldung, die dem tatsächlichen Zustand entspricht,
**damit** ich nicht nachprüfen oder doppelt löschen muss.

## Akzeptanzkriterien

Kurzfassung, verbindlich ist die Spec (AK-1 bis AK-7):

- [ ] 204/200 (auch ohne oder mit beliebigem Body) → Erfolg
- [ ] Fehler beim DELETE → Tool liest nach: weg → Erfolg mit Hinweis; noch da → `ERROR:` mit Status und Meldung; Lesen scheitert → `ERROR:` „unklar, ob gelöscht“
- [ ] Gilt auch für `delete_contact_details`
- [ ] Kein `delete_*`-Tool liefert mehr die generische MCP-Fehlermeldung

## Aufgaben

- An die Software Factory übergeben (Issue #167)
- Beim nächsten echten Löschen eines Entwurfs Status und Body der API-Antwort festhalten

# User Story 076: Alle Tools – VerifiedDelete für delete_* und einheitliches Fehlerformat

> **GitHub Issue:** [#185 – US-0076: Alle Tools – VerifiedDelete für delete_* und einheitliches Fehlerformat](https://github.com/RalfGuder/MCP-easyVerein/issues/185) (Factory; Story-Issue [#182](https://github.com/RalfGuder/MCP-easyVerein/issues/182) geschlossen)
> **Spec:** `features/US-0076-verified-delete-einheitliche-fehler/spec.md` (Vertrag für die Software Factory, AK-1 bis AK-16)
> **Folgt aus:** [[073-delete-fehlerbehandlung|US-0073]] (#175, PR #177)

## User Story

**Als** Kassenwart oder Vorstand, der per MCP Datensätze in easyVerein liest, anlegt, ändert und löscht,
**möchte ich** bei jedem Tool Rückmeldungen, die dem tatsächlichen Zustand entsprechen, und Fehler in einem einheitlichen Format,
**damit** ich nach einem API-Fehler nicht selbst nachprüfen muss, ob wirklich gelöscht wurde, und alle Tools sich gleich verhalten.

## Ausgangslage

- Nur `delete_invoice` und `delete_contact_details` nutzen seit US-0073 `VerifiedDelete` (Nachlesen nach Fehler). Die übrigen 20 `delete_*`-Tools fangen Fehler selbst ab und melden `ERROR: <Typ>: <Meldung>\nInner: …`.
- Für alle 22 Ressourcen gibt es ein `Get*Async` im API-Client, das Nachlesen ist überall möglich.
- Bei 404 auf DELETE meldet `delete_invoice` heute „has been deleted“ samt Hinweis, auch wenn die ID nie existiert hat.

## Akzeptanzkriterien

- [ ] AK-1: Alle 22 `delete_*`-Tools nutzen `VerifiedDelete`: Erfolg → Erfolgsmeldung; Fehler und Datensatz weg → Erfolg mit Hinweis auf den API-Fehler; Fehler und Datensatz noch da → `ERROR:` mit Statuscode und Meldung; Nachlesen scheitert ebenfalls → `ERROR:` „unclear whether … was deleted“; 401/403 → `ERROR:` „was not deleted. Authentication failed“ ohne Nachlesen.
- [ ] AK-2: Jedes Tool behält im Erfolgsfall seinen heutigen Erfolgstext (z. B. „has been moved to the wastebasket“ bei `delete_inventory_object`).
- [ ] AK-3: Ein Datensatz, der beim Nachlesen im Papierkorb liegt (Lösch-Kennzeichen gesetzt), gilt als gelöscht. Woran der Papierkorb-Zustand je Ressource erkennbar ist, wird geprüft und per Test abgesichert.
- [ ] AK-4: Antwortet DELETE mit 404 und ergibt das Nachlesen „nicht gefunden“, meldet das Tool `<Resource> does not exist (nothing to delete).` – ohne `ERROR:` und ohne „has been deleted“. Das ersetzt EC-1 aus US-0073 und gilt auch für `delete_invoice` und `delete_contact_details`.
- [ ] AK-5: Alle Tools (get, list, create, update, delete und Sonderfunktionen) melden API-Fehler einheitlich: `ERROR: <Was ist passiert>. API error: HTTP <code>: <Typ>: <Meldung>`. Der Statuscode steht nur da, wenn er bekannt ist und nicht schon in der Meldung vorkommt. Der Anhang `\nInner: …` entfällt; eine innere Meldung erscheint nur, wenn sie zusätzliche Information enthält.
- [ ] AK-6: Das Präfix `ERROR: ` und das Format kommen aus einem gemeinsamen Helfer in der Server-Schicht; Eingabefehler (z. B. ungültiges Datum, unbekannter `kind`) nutzen denselben Helfer.
- [ ] AK-7: Ein Abbruch durch den Aufrufer wird weitergereicht. Kein Tool liefert bei einer Exception des API-Clients die generische MCP-Fehlermeldung (Reflection-Test über alle Tools, nicht nur `delete_*`).
- [ ] AK-8: Die bestehenden Tests sind an das neue Format angepasst; Coverage mindestens 70 %.

## Aufgaben

- [x] Spec per `/write-spec` schreiben (`features/US-0076-verified-delete-einheitliche-fehler/spec.md`)
- [x] An die Software Factory übergeben (#185)
- [ ] Nach dem Merge live prüfen: Papierkorb-Erkennung beim Nachlesen (mindestens `invoice`, `inventory_object`) und 404-Meldung

## Technische Hinweise

- `VerifiedDelete` und `DeleteTarget` liegen in `src/MCP.EasyVerein.Server/Tools/`. `DeleteTarget` braucht eine optionale eigene Erfolgsmeldung (AK-2).
- Statuscode: `HttpRequestException.StatusCode` (vom API-Client seit US-0073 gesetzt); `UnauthorizedAccessException` (401/403) hat keinen Statuscode, die Infrastruktur-Meldung ist deutsch – Tool-Antwort bleibt englisch.
- Papierkorb: `GET /api/v2.0/wastebasket/<ressource>/` braucht einen Trailing-Slash (sonst 301). Gelöschte Belege tragen `_deletedBy`; `InventoryObject`/`InventoryObjectGroup` haben einen Soft-Deleted-Filter.
- `ErrorPrefix` gibt es heute nur in `InvoiceTools` (US-0072) – wird zentral.
- Antwortformat-Regeln aus `CLAUDE.md` (ToolJson, kompakt) gelten weiter; Fehler bleiben Text, kein JSON.

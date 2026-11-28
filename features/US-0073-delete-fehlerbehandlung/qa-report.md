# QA-Bericht: US-0073 delete_invoice/delete_contact_details – Rückmeldung entspricht dem Zustand

**Datum:** 2026-11-28 · **Ergebnis:** READY (keine Critical/High-Befunde)

## Vorgehen
- Unit-Tests: `DeleteVerificationTests` (Server, gemockter Client, 36 Fälle inkl. aller 22 `delete_*`-Tools) und `DeleteResponseTests` (Infrastructure, gemockter HttpMessageHandler, 5 Fälle).
- Ende-zu-Ende: gebauter MCP-Server über stdio (JSON-RPC `tools/call`) gegen eine lokale Fake-API (Python), keine echte easyVerein-API.
- Gesamte Suite: 672 Tests grün (Domain 163, Application 13, Infrastructure 257, Server 239).

## Akzeptanzkriterien
| AK | Ergebnis | Beleg |
|----|----------|-------|
| AK-1 204 ohne Body → Erfolg | ✅ | Unit + E2E: `Invoice with ID 42 has been deleted.` |
| AK-2 200 mit beliebigem Body → Erfolg | ✅ | Unit (leer, JSON, HTML) + E2E (`not json`) |
| AK-3 Fehler + nicht gefunden → Erfolg mit Hinweis | ✅ | E2E: `… has been deleted. Note: the API reported an error while deleting (HTTP 500, …)` |
| AK-4 Fehler + noch vorhanden → `ERROR:` mit Status/Meldung | ✅ | E2E: `ERROR: Invoice with ID 42 was not deleted and still exists. API error: HTTP 500, …` |
| AK-5 Fehler + Lesen scheitert → `ERROR:` „unklar“ | ✅ | E2E: `ERROR: It is unclear whether Invoice with ID 42 was deleted. … (HTTP 503 …)` |
| AK-6 gilt für delete_contact_details | ✅ | Unit + E2E, gleiche Fälle |
| AK-7 kein delete_* liefert generische MCP-Meldung | ✅ | Theory über alle 22 per Reflection gefundenen `delete_*`-Tools mit werfendem Client → jedes beginnt mit `ERROR:` |

## Edge Cases
- EC-1 (404 beim DELETE, danach nicht gefunden): ✅ Hinweis nennt 404.
- EC-2 (Abbruch per CancellationToken): ✅ wird weitergeworfen, kein Nachlesen (auch Abbruch während des Nachlesens).
- EC-3 (Timeout): ✅ Nachlesen entscheidet; Hinweis enthält die Timeout-Meldung ohne Statuscode.

## Sicherheit
- Keine neuen Eingaben oder Dienste. Die Antwort enthält den API-Fehlertext (wie bisher bei allen anderen `delete_*`-Tools); der API-Key erscheint darin nicht.

## Befunde
- Low: Bei Kontaktdaten lautet ein Satz grammatisch unsauber „Contact details … was not deleted“. Inhaltlich korrekt, kein Einfluss auf Tests.

## Nachtrag: Review-Runde PR #177 (2026-11-28)
- Statuscode-Erkennung: `[GeneratedRegex]` mit `[0-9]` und Zeitlimit, `int.TryParse` (wirft nie). Test mit arabisch-indischen Ziffern ✅
- Ungültiger API-Token (401/403) beim Löschen → `ERROR: … was not deleted. Authentication failed (HTTP 401). Please check the API token.` ohne Nachlesen ✅
- Statuscode erscheint nur einmal (kein Präfix, wenn er schon in der Meldung steht) ✅
- Programmierfehler (`NullReferenceException`, `ArgumentException` …) werden nicht als API-Fehler gemeldet, sondern weitergereicht; `null`-Argumente → `ArgumentNullException` ✅
- Grammatik Kontaktdaten: „were not deleted and still exist“ ✅ (Befund Low erledigt)
- 404 beim Löschen bleibt Erfolg mit Hinweis (Spec EC-1).
- Tests: 676 grün (13/163/257/243).

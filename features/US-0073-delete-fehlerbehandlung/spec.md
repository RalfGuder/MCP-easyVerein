# US-0073: delete_invoice und delete_contact_details – Rückmeldung entspricht dem tatsächlichen Zustand

**Status:** Approved
**Erstellt:** 2026-11-28
**Issue:** #175 (Bug-Bericht: #167)

## Abhängigkeiten
- Keine

## Ausgangslage
`delete_invoice(id: 608503659)` (Entwurf ohne Nummer, ohne Buchung) antwortete am 2026-11-28 mit der generischen MCP-Meldung `An error occurred invoking 'delete_invoice'.` Direkt danach lieferte `get_invoice(608503659)` `Invoice with ID 608503659 not found.` – der Beleg war gelöscht. Ursache: `delete_invoice` (`InvoiceTools.cs`) und `delete_contact_details` (`ContactDetailsTools.cs`) fangen als einzige `delete_*`-Tools keine Exception ab. Wirft der API-Client, sieht der Nutzer weder Statuscode noch Meldung. Alle anderen `delete_*`-Tools antworten in diesem Fall mit `ERROR: <Typ>: <Meldung>`. Warum der API-Client trotz erfolgreichem Löschen eine Exception wirft, ist offen (unerwarteter Statuscode, abweichender Body, Timeout nach dem Löschen).

## User Stories
- Als Kassenwart, der per MCP einen Beleg-Entwurf löscht, möchte ich eine Rückmeldung, die dem tatsächlichen Zustand entspricht, damit ich nicht nachprüfen oder doppelt löschen muss.
- Als LLM-Agent möchte ich bei einem echten Fehler Statuscode und Meldung sehen, damit ich dem Nutzer den Grund nennen kann.

## Außerhalb des Umfangs
- Löschen finalisierter Belege (API-seitig unveränderlich; Workaround über Entwurf und Papierkorb bleibt manuell)
- Endgültiges Löschen aus dem Papierkorb (`wastebasket`)
- Andere `delete_*`-Tools, die schon `ERROR: …` liefern (nur Konsistenz prüfen, siehe AK-7)
- Behebung der eigentlichen Ursache im API-Client, falls sie sich ohne Live-Fall nicht reproduzieren lässt

## Akzeptanzkriterien
- [x] AK-1: Angenommen die API antwortet auf DELETE mit 204 ohne Body, wenn `delete_invoice` aufgerufen wird, dann meldet das Tool Erfolg (`Invoice with ID <id> has been deleted.`).
- [x] AK-2: Angenommen die API antwortet auf DELETE mit 200 und beliebigem Body (auch leer oder kein JSON), wenn `delete_invoice` aufgerufen wird, dann meldet das Tool Erfolg.
- [x] AK-3: Angenommen DELETE schlägt fehl (Fehlerstatus oder Exception) und ein anschließendes Lesen des Belegs ergibt „nicht gefunden“, wenn `delete_invoice` aufgerufen wird, dann meldet das Tool Erfolg und fügt einen Hinweis an, dass die API beim Löschen einen Fehler gemeldet hat, mit Statuscode (falls vorhanden) und Meldung.
- [x] AK-4: Angenommen DELETE schlägt fehl und der Beleg ist beim anschließenden Lesen noch vorhanden, wenn `delete_invoice` aufgerufen wird, dann antwortet das Tool mit einer Meldung, die mit `ERROR:` beginnt und Statuscode (falls vorhanden) und Meldung der API nennt.
- [x] AK-5: Angenommen DELETE schlägt fehl und auch das anschließende Lesen schlägt fehl, wenn `delete_invoice` aufgerufen wird, dann antwortet das Tool mit `ERROR: …` und sagt ausdrücklich, dass unklar ist, ob der Beleg gelöscht wurde.
- [x] AK-6: AK-1 bis AK-5 gelten sinngemäß für `delete_contact_details` (Prüfung über das Lesen der Kontaktdaten).
- [x] AK-7: Angenommen alle `delete_*`-Tools werden aufgerufen und der API-Client wirft eine Exception, dann liefert keines die generische MCP-Fehlermeldung, sondern jedes eine Antwort, die mit `ERROR:` beginnt (oder nach AK-3 Erfolg meldet).

## Edge Cases
- EC-1: DELETE liefert 404 (Beleg existierte nicht oder war schon gelöscht) → Prüfung ergibt „nicht gefunden“ → Erfolg mit Hinweis nach AK-3; der Hinweis nennt 404.
- EC-2: DELETE wird abgebrochen (CancellationToken) → keine Prüfung, keine Erfolgsmeldung; Abbruch wird wie bisher weitergereicht.
- EC-3: Timeout beim DELETE → Prüfung per Lesen entscheidet nach AK-3 bis AK-5.

## Technische Anforderungen
- Keine Aufrufe der echten easyVerein-API in Tests; DELETE- und GET-Antworten werden gemockt (204, 200 mit/ohne Body, 404, 500, Exception).
- Fehlermeldungen folgen dem bestehenden `ERROR: …`-Muster.

## Offene Fragen
- [x] Welche Antwort liefert easyVerein auf `DELETE /invoice/{id}` für einen Entwurf tatsächlich (Status, Body)? Beim nächsten echten Löschen eines Entwurfs mitschneiden, um die Ursache im API-Client gezielt zu beheben.
  - **Live-Prüfung 2026-11-28 (Stand `7ac04cd`):** `delete_invoice` auf einen frischen Entwurf ohne Buchung (608510814) antwortete `Invoice with ID 608510814 has been deleted.` ohne `Note:`, die API meldete also Erfolg (2xx). `get_invoice` lieferte danach „not found“.
  - Der Entwurf landet dabei im Papierkorb (`GET /api/v2.0/wastebasket/invoice/`, Trailing-Slash nötig, sonst 301), nicht endgültig gelöscht. Endgültig erst per `DELETE /api/v2.0/wastebasket/invoice/{id}/` (204).
  - Der Fehler aus #167 (generische MCP-Meldung) trat dabei nicht auf und ist damit nicht reproduziert. Tritt er erneut auf, entscheidet jetzt das Nachlesen über die Antwort.

## Product Decisions
- Nach einem Fehler entscheidet ein erneutes Lesen über die Rückmeldung: Die Meldung soll dem tatsächlichen Zustand entsprechen (Lehre aus PR #131). (2026-11-28)
- `delete_contact_details` wird mitbehoben, weil es dasselbe Muster ohne Fehlerbehandlung hat; danach behandeln alle `delete_*`-Tools Fehler einheitlich. (2026-11-28)
- Die eigentliche Ursache im API-Client bleibt offen, solange sie nicht reproduzierbar ist; die Spec sichert das Verhalten des Tools ab. (2026-11-28)

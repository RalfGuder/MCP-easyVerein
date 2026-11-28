# User Story 074: Rechnungs- und Leistungsdatum per API setzen

> **GitHub Issue:** [#172 – US-0074 Rechnungs- und Leistungsdatum per API setzen](https://github.com/RalfGuder/MCP-easyVerein/issues/172)
> **Spec:** `features/US-0074-invoice-datum/spec.md` (Vertrag für die Software Factory)
> **Folge-Story:** US-0075 PDF-Upload per API (Roadmap)

## User Story

**Als** Kassenwart, der Kassenbons per MCP erfasst,
**möchte ich** Rechnungs- und Leistungsdatum direkt beim Anlegen angeben,
**damit** der Beleg das Datum des Bons trägt, ohne dass ich die easyVerein-Oberfläche öffne.

## Akzeptanzkriterien

Kurzfassung, verbindlich ist die Spec (AK-1 bis AK-10):

- [ ] `create_invoice`/`update_invoice`: optionale Parameter `date`, `dateItHappend` (`YYYY-MM-DD`)
- [ ] Anlegen: fehlendes `dateItHappend` = `date`; Ändern: nur Angegebenes wird gesendet
- [ ] `update_invoice` liest neu; nicht übernommenes Datum → `WARNING:`
- [ ] Ungültiges Format → `ERROR:` ohne API-Aufruf
- [ ] Kalendertag bleibt in jeder Server-Zeitzone erhalten

## Aufgaben

- An die Software Factory übergeben (Issue #172)
- Nach dem Merge live prüfen, wie die API ein Datum an finalisierten Belegen behandelt

## Technische Hinweise

- Felder sind im Domain-Modell schon vorhanden (`InvoiceFields.Date`, `InvoiceFields.DueDate` = `dateItHappend`).

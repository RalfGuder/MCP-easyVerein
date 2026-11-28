# User Story 072: Belegart und Zahlungsinformation in jeder Schreibweise

> **GitHub Issue:** [#166 – create_invoice dokumentiert kind/paymentInformation großgeschrieben](https://github.com/RalfGuder/MCP-easyVerein/issues/166)
> **Spec:** `features/US-0072-invoice-enum-werte/spec.md` (Vertrag für die Software Factory)
> **Abhängig von:** –

## User Story

**Als** LLM-Agent, der Belege per MCP anlegt,
**möchte ich** in der Tool-Beschreibung die Werte sehen, die die API wirklich annimmt, und jede Groß-/Kleinschreibung verwenden dürfen,
**damit** mein erster Aufruf von `create_invoice`/`update_invoice` gelingt.

## Akzeptanzkriterien

Kurzfassung, verbindlich ist die Spec (AK-1 bis AK-6):

- [ ] Doku nennt nur API-Schreibweise (`expense`, `selfIssuedReceipt`, `nothing`, `cash` …)
- [ ] Eingabe wird ohne Rücksicht auf Groß-/Kleinschreibung auf den API-Code abgebildet, auch in `update_invoice`
- [ ] Unbekannter Wert → `ERROR:` mit allen zulässigen Werten, kein API-Aufruf
- [ ] `null`/leer wie bisher

## Aufgaben

- An die Software Factory übergeben (Issue #166)
- Nach dem Merge live prüfen, ob die API `selfIssuedReceipt` beim Anlegen annimmt

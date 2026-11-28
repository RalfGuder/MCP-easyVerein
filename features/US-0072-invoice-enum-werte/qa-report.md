# QA-Bericht: US-0072 create_invoice/update_invoice – Belegart und Zahlungsinformation in jeder Schreibweise (#174)

**Spec:** [spec.md](spec.md) · **Design:** [design.md](design.md)
**Getestet am:** 2026-11-28 · **Commit:** `197b48d`

## Ergebnis
**Produktionsreif:** Ja
- Akzeptanzkriterien: 6 von 6 bestanden
- Bugs: Critical 0 · High 0 · Medium 0 · Low 0

## Akzeptanzkriterien
- ✅ AK-1: `tools/list` am laufenden Server (stdio) geprüft. Die Beschreibung von `create_invoice` und die Parameter-Beschreibungen von `kind`/`paymentInformation` beider Tools nennen nur `balance, donation, membership, revenue, expense, cancel, credit, selfIssuedReceipt` bzw. `nothing, account, debit, cash`. Abgesichert durch Reflection-Tests auf die Description-Attribute.
- ✅ AK-2: `Expense`/`Nothing` → POST-Body enthält `"kind":"expense"`, `"paymentInformation":"nothing"` (Test mit echtem API-Client und gemocktem HttpMessageHandler).
- ✅ AK-3: `SELFISSUEDRECEIPT` und `selfissuedreceipt` → `selfIssuedReceipt` im POST-Body.
- ✅ AK-4: `update_invoice` mit `Revenue`/`CASH` → PATCH-Body `"kind":"revenue"`, `"paymentInformation":"cash"`.
- ✅ AK-5: `kind: "Ausgabe"` bzw. `paymentInformation: "Bar"` → Antwort beginnt mit `ERROR:`, nennt Parameter, Wert und alle zulässigen Werte. Der Handler bekommt keinen Request. Live am stdio-Server geprüft: kein Netzwerkzugriff.
- ✅ AK-6: `update_invoice` lässt `null`, `""`, `"   "` und `"null"` im PATCH weg. `create_invoice` lässt sie nach dem Review (PR #176) ebenfalls im POST weg, wie bisher bei `null`.

## Edge Cases
- ✅ EC-1: `" expense "` → `expense`.
- ✅ EC-2: Beide ungültig → eine `ERROR:`-Meldung mit zwei Zeilen (je Parameter mit zulässigen Werten), kein API-Aufruf.
- ✅ EC-3: `expense` und `selfIssuedReceipt` werden unverändert gesendet.

## Bugs
- Keine.

## Sicherheit
- Keine Auffälligkeiten. Die Fehlermeldung gibt den Eingabewert zurück. Das ist unkritisch, weil die Tool-Ausgabe nie als HTML gerendert wird. Es gibt keine neuen Netzwerkzugriffe und keine Geheimnisse in Ausgaben.

## Automatisierte Tests
- Unit: 669 Tests grün (Domain 178, Application 13, Infrastructure 252, Server 226). Neu: `InvoiceCodesTests` (Domain), `InvoiceEnumValuesTests` (Server, Request-Body über gemockten HttpMessageHandler).
- Coverage: `InvoiceCodes` 100 %, `InvoiceTools` 92 % Zeilen.
- E2E: Im Stack nicht vorgesehen. Stattdessen wurde der Server per stdio manuell abgefragt (`tools/list`, `tools/call`).

## Screenshots
- Keine: Es gibt keine Oberfläche, der MCP-Server läuft über stdio.

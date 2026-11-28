# US-0072: create_invoice/update_invoice – Belegart und Zahlungsinformation in jeder Schreibweise

**Status:** Approved
**Erstellt:** 2026-11-28
**Issue:** #174 (Bug-Bericht: #166)

## Abhängigkeiten
- Keine

## Ausgangslage
`create_invoice` nennt in Tool-Beschreibung und Parameter-Doku großgeschriebene Werte für `kind` (`Balance`, `Expense`, `Selfissuedreceipt` …) und `paymentInformation` (`Nothing`, `Cash` …). Die easyVerein-API (v2.0) akzeptiert nur ihre eigenen Codes und antwortet sonst mit HTTP 400, z. B. `{"kind":["\"Expense\" ist keine gültige Option."],"paymentInformation":["\"Nothing\" ist keine gültige Option."]}` (live, 2026-11-28). Ein LLM-Client, der der Doku folgt, scheitert so beim ersten Versuch. `update_invoice` hat dieselben Parameter, dokumentiert aber gar keine Werte und reicht die Eingabe ungeprüft durch.

Gültige API-Codes (live bestätigt bzw. aus API-Antworten):
- `kind`: `balance`, `donation`, `membership`, `revenue`, `expense`, `cancel`, `credit`, `selfIssuedReceipt`
- `paymentInformation`: `nothing`, `account`, `debit`, `cash`

## User Stories
- Als LLM-Agent, der Belege per MCP anlegt, möchte ich in der Tool-Beschreibung die Werte sehen, die die API wirklich annimmt, damit mein erster Aufruf gelingt.
- Als Kassenwart möchte ich, dass `Expense` oder `EXPENSE` genauso funktioniert wie `expense`, damit ein Tippfehler in der Groß-/Kleinschreibung keinen fehlgeschlagenen Aufruf verursacht.
- Als Nutzer möchte ich bei einem ungültigen Wert sofort eine verständliche Meldung mit den zulässigen Werten bekommen, statt eines rohen HTTP-400-Fehlers.

## Außerhalb des Umfangs
- Andere Parameter mit festen Werten (`mode`, `offerStatus`) und andere Tools mit ähnlichem Muster (z. B. Contact-Details-Log, Custom-Field, Lending); bei Bedarf eigene Story
- Neue Belegarten oder Zahlungsarten
- Änderungen an `create_receipt` (setzt `kind` und `paymentInformation` selbst)

## Akzeptanzkriterien
- [x] AK-1: Angenommen `tools/list` wird abgerufen, dann nennen die Beschreibung von `create_invoice` und die Parameter-Beschreibungen von `kind` und `paymentInformation` in `create_invoice` und `update_invoice` die gültigen Werte in API-Schreibweise (`balance`, `donation`, `membership`, `revenue`, `expense`, `cancel`, `credit`, `selfIssuedReceipt` bzw. `nothing`, `account`, `debit`, `cash`) und keine großgeschriebenen Varianten wie `Expense` oder `Selfissuedreceipt`.
- [x] AK-2: Angenommen `create_invoice` wird mit `kind: "Expense"` und `paymentInformation: "Nothing"` aufgerufen, dann sendet das Tool an die API `kind: "expense"` und `paymentInformation: "nothing"`.
- [x] AK-3: Angenommen `create_invoice` wird mit `kind: "SELFISSUEDRECEIPT"` oder `"selfissuedreceipt"` aufgerufen, dann sendet das Tool `kind: "selfIssuedReceipt"`.
- [x] AK-4: Angenommen `update_invoice` wird mit `kind: "Revenue"` und `paymentInformation: "CASH"` aufgerufen, dann enthält der PATCH-Body `kind: "revenue"` und `paymentInformation: "cash"`.
- [x] AK-5: Angenommen `create_invoice` oder `update_invoice` wird mit einem unbekannten Wert aufgerufen (z. B. `kind: "Ausgabe"`), dann ruft das Tool die API nicht auf und antwortet mit einer Meldung, die mit `ERROR:` beginnt, den ungültigen Wert und den Parameternamen nennt und alle zulässigen Werte aufzählt.
- [x] AK-6: Angenommen `kind` bzw. `paymentInformation` ist `null` oder leer, dann verhält sich das Tool wie bisher: `create_invoice` übernimmt den bisherigen Umgang mit fehlenden Werten, `update_invoice` lässt das Feld im PATCH weg.

## Edge Cases
- EC-1: Wert mit Leerzeichen am Rand (`" expense "`) → wird wie `expense` behandelt.
- EC-2: Beide Parameter ungültig → die Meldung nennt beide Parameter mit ihren zulässigen Werten; kein API-Aufruf.
- EC-3: Gültiger, schon korrekt geschriebener Wert (`expense`) → unverändert gesendet (Regression).

## Technische Anforderungen
- Keine Aufrufe der echten easyVerein-API in Tests; der gesendete Request-Body wird über den gemockten `HttpMessageHandler` geprüft.
- Fehlermeldungen für den Nutzer folgen dem bestehenden `ERROR: …`-Muster der Tools.

## Offene Fragen
- [x] Nimmt die API `selfIssuedReceipt` beim Anlegen in genau dieser Schreibweise an? Bisher nur als Rückgabewert belegt (Beleg 544). Nach dem Merge live prüfen.
  - **Ja (Live-Prüfung 2026-11-28, Stand `7ac04cd`):** `create_invoice` mit `kind: "SELFISSUEDRECEIPT"` und `paymentInformation: "Nothing"` sendete `selfIssuedReceipt`/`nothing`; die API legte den Test-Entwurf 608510814 damit an und lieferte die Werte beim Lesen unverändert zurück. Ungültige Werte (`Ausgabe`, `Bar`) wurden ohne API-Aufruf mit einer gemeinsamen `ERROR:`-Meldung abgelehnt.
  - Nebenbefund: Bei `selfIssuedReceipt` setzt easyVerein den Empfänger selbst auf die Vereinsadresse; der übergebene `receiver` wird überschrieben.

## Product Decisions
- Doku korrigieren **und** Eingabe normalisieren: Ein LLM-Client soll nicht am ersten Versuch scheitern, auch wenn er aus Gewohnheit großschreibt. (2026-11-28)
- Ungültige Werte werden vor dem API-Aufruf abgelehnt, damit der Nutzer die zulässigen Werte sofort sieht, statt eines rohen HTTP 400. (2026-11-28)
- `update_invoice` wird mit erfasst, weil es dieselben Parameter hat und sonst denselben Fehler zeigt. (2026-11-28)
- `selfIssuedReceipt` in Camel-Case: so liefert die API den Wert zurück (Beleg 544). (2026-11-28)

# Design: US-0072 create_invoice/update_invoice – Belegart und Zahlungsinformation in jeder Schreibweise

**Spec:** [spec.md](spec.md)

## A) Komponenten
```
MCP-Server
+-- Domain: Werteliste "Belegart" (kind) und "Zahlungsinformation" (paymentInformation)
|   +-- kennt die gültigen API-Codes in API-Schreibweise
|   +-- bildet eine Eingabe (Groß-/Kleinschreibung egal, Leerzeichen am Rand egal) auf den API-Code ab
+-- Server: Tools create_invoice / update_invoice
    +-- Beschreibungen nennen die Werte in API-Schreibweise
    +-- prüfen beide Werte vor dem API-Aufruf, melden ungültige Werte gesammelt mit ERROR
```

## B) Datenmodell
Keine neuen gespeicherten Daten. Es gibt zwei feste Wertelisten:
- Belegart: balance, donation, membership, revenue, expense, cancel, credit, selfIssuedReceipt
- Zahlungsinformation: nothing, account, debit, cash

Gespeichert in: Code (Domain-Schicht), nirgends sonst.

## C) Technische Entscheidungen
- **Wertelisten in der Domain-Schicht:** Die gültigen Codes sind Fachwissen über die easyVerein-API und gehören zu den übrigen Feld-Definitionen der Belege. So bleiben Beschreibung, Prüfung und Fehlermeldung aus einer Quelle und können nicht auseinanderlaufen.
- **Abbildung ohne Rücksicht auf Groß-/Kleinschreibung:** Jede Schreibweise eines gültigen Werts wird auf die exakte API-Schreibweise gebracht (z. B. `SELFISSUEDRECEIPT` → `selfIssuedReceipt`). Leerzeichen am Rand werden entfernt.
- **Prüfung vor dem Aufruf:** Ist ein Wert unbekannt, ruft das Tool die API nicht auf und antwortet mit `ERROR:`, nennt Parameter, Wert und alle zulässigen Werte. Sind beide Werte ungültig, kommt eine Meldung mit beiden Parametern.
- **Leere Werte wie bisher:** Fehlt ein Wert, ist er leer, besteht nur aus Leerzeichen oder ist das Wort „null", wird nichts geprüft und der Wert gilt als fehlend: `create_invoice` lässt das Feld im POST weg (so wie bisher bei `null`), `update_invoice` lässt es im PATCH weg (wie bisher). Beide Tools verhalten sich damit gleich (Review PR #176, 2026-11-28).
- **Tests über den echten HTTP-Client:** Neben Tests mit gemocktem Client prüfen Tests den tatsächlich gesendeten Request-Body über einen gemockten HTTP-Handler (Vorgabe der Spec).

## D) Abhängigkeiten
- Keine neuen Pakete

## E) Backend nötig?
Nein. Reine Änderung im lokalen MCP-Server, keine neuen Dienste.

## Decision Log
- **Wertelisten als statische Domain-Klassen mit Normalisierung** | **Alternative:** C#-Enums mit JSON-Konverter auf der Entity | **Abwägung:** Enums würden das Lesen fremder/neuer API-Werte brechen (die Entity muss jeden Rückgabewert annehmen); statische Listen betreffen nur die Eingabe der Tools. (2026-11-28)
- **create_receipt bleibt unverändert** | **Alternative:** auch dort normalisieren | **Abwägung:** Außerhalb des Umfangs laut Spec; das Tool setzt die Codes bereits korrekt selbst. (2026-11-28)

## Umsetzung
- Neue Domain-Klasse `InvoiceCodes` mit den beiden Wertelisten und der Abbildung auf den API-Code (Groß-/Kleinschreibung und Leerzeichen am Rand egal).
- `create_invoice` und `update_invoice` bilden `kind`/`paymentInformation` vor dem API-Aufruf ab. Ungültige Werte führen zu einer gemeinsamen `ERROR:`-Meldung (eine Zeile pro Parameter), es gibt keinen API-Aufruf.
- Tool- und Parameter-Beschreibungen nennen nur noch die API-Schreibweise. `create_invoice` hat dafür neue Parameter-Beschreibungen für `kind` und `paymentInformation` bekommen.
- Leere Werte (`null`, leer, nur Leerzeichen, `"null"`) gelten bei beiden Tools als fehlend und werden auf `null` gesetzt: Das Feld fehlt im POST bzw. PATCH. Nach dem Review (PR #176) gilt das auch für `create_invoice`, das vorher `""` an die API weitergab und dann eine Fehlermeldung der API zurückbekam.
- Die Wertelisten liegen in `InvoiceCodes` als nicht beschreibbare Listen; die Abbildung läuft über ein `FrozenDictionary` (Groß-/Kleinschreibung egal). Die Tool-Beschreibungen nutzen zwei Konstanten in `InvoiceTools`, die Tests prüfen sie gegen `InvoiceCodes`.
- Abweichung vom Plan: keine.

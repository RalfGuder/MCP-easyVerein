# QA-Bericht: US-0076 VerifiedDelete und einheitliches Fehlerformat

**Datum:** 2026-11-28
**Ergebnis:** Bestanden (alle Akzeptanzkriterien durch automatisierte Tests abgedeckt; keine Live-Prüfung gegen easyVerein)

## Testlauf
- `dotnet build --configuration Release`: 0 Fehler, 0 Warnungen
- `dotnet test --configuration Release`: 1236 Tests grün (Domain 181, Application 13, Infrastructure 257, Server 785)
- Coverage (Server.Tests, Paket `MCP.EasyVerein.Server`): 87,2 % Zeilen; `ToolError`, `VerifiedDelete`, `DeleteTarget` je 100 %

## Akzeptanzkriterien
| AK | Ergebnis | Nachweis |
|----|----------|----------|
| AK-1 Erfolg → Erfolgstext unverändert, kein Nachlesen | ✅ | `AllToolsErrorTests.DeleteTool_WhenDeleteSucceeds_ReportsSuccessWithoutReRead` (22 Tools, genau 1 API-Aufruf) |
| AK-2 Fehler + weg → Erfolg + `Note:` | ✅ | `DeleteTool_WhenErrorAndGone_ReportsSuccessWithNote` (22 Tools), `DeleteVerificationTests` |
| AK-3 Fehler + noch da → `ERROR: … was not deleted and still exists.` | ✅ | `DeleteTool_WhenErrorAndStillExists_ReturnsError` (500 und 404, 22 Tools) |
| AK-4 Lesen scheitert → `ERROR: It is unclear whether …` | ✅ | `DeleteTool_WhenErrorAndReReadFails_ReturnsUnclear` (Timeout + Netzwerkfehler) |
| AK-5 401/403 → kein Nachlesen, englisch | ✅ | `DeleteTool_WhenAuthenticationFails_ReturnsErrorWithoutReRead` (22 Tools × 401/403) |
| AK-6 404 + nicht gefunden → `does not exist (nothing to delete).` | ✅ | `DeleteTool_When404AndNotFound_ReportsDoesNotExist` (inkl. invoice, contact_details) |
| AK-7 Papierkorb gilt als gelöscht, Test je Ressource | ✅ | `DeleteTool_WhenErrorAndInWastebasket_ReportsSuccessWithNote` (booking, invoice, lending, inventory_object, inventory_object_group); `WastebasketTools_MatchTheEntitiesWithDeletionMarker` sichert die Liste |
| AK-8 Format `ERROR: <Vorgang>. API error: HTTP <code>: <Typ>: <Meldung>` | ✅ | `Tool_WhenClientThrows_ReturnsErrorInCommonFormat` (alle 112 Tools), `ToolErrorTests` |
| AK-9 Vorgangs-Vorlagen | ✅ | `Tool_WhenClientThrows_NamesTheOperation`, `ToolErrorTests.Operations_FollowTheTemplates` |
| AK-10 `HTTP <code>: ` entfällt | ✅ | `Describe_WhenMessageContainsStatus_OmitsPrefix`, `Describe_WithoutStatus_OmitsPrefix` |
| AK-11 `Cause:` nur bei neuer Info, kein `Inner:` | ✅ | `Describe_WithNewInnerMessage_AppendsCause`, `Describe_WithEmptyOrRepeatedInnerMessage_OmitsCause`; Reflection-Test prüft „kein `Inner:`“ |
| AK-12 Kürzung nach 500 Zeichen | ✅ | `Describe_WithLongMessage_Truncates`, `Describe_WithMessageOf500Chars_KeepsIt` |
| AK-13 Eingabefehler behalten Text | ✅ | Bestehende Tests (`InvoiceEnumValuesTests`, `CreateReceiptDateTests`, `GetTokenToolsTests`) unverändert grün |
| AK-14 `get_*` 404 → `<Resource> with ID <n> not found.` | ✅ | Bestehende get-Tests; `get_custom_tax_rate` jetzt „Custom tax rate“ |
| AK-15 Abbruch wird weitergereicht | ✅ | `Tool_WhenCallerCancels_PassesOnCancellation` (alle Tools), `IsReported_PassesOnCallerCancellation` |
| AK-16 keine generische MCP-Meldung | ✅ | `Tool_WhenClientThrows_ReturnsErrorInCommonFormat` (alle Tools, inkl. `get_invoice`, `get_contact_details`, `create_contact_details`) |

## Edge Cases
- EC-1 (DELETE auf Papierkorb-Eintrag): kein Vorab-Check; 404 + Papierkorb-Eintrag → Erfolg + `Note:` (Test AK-7 mit 404).
- EC-2/EC-3/EC-4: durch AK-3/AK-4-Tests mit 404 bzw. Timeout abgedeckt.
- EC-5: `ToolErrorTests.Describe_WithAuthenticationFailure_IsEnglish`.
- EC-6: `Format_WithEmptyMessage_KeepsFormat`.
- EC-7: `GetToken_OnException_RedactsPassword` (Passwort auch in `Cause:` ersetzt).

## Sicherheitscheck
- Fehlertexte enthalten nur Exception-Typ und -Meldung des API-Clients; der API-Schlüssel steht nie in diesen Meldungen (Header).
- `get_token`: Passwort wird im gesamten Fehlertext (inkl. innerer Meldung) durch `***` ersetzt; ein Token existiert im Fehlerfall nicht.
- HTML-Fehlerseiten werden auf 500 Zeichen gekürzt.

## Offen / nicht geprüft
- Live-Verhalten von easyVerein (GET auf Papierkorb-Einträge je Ressource, DELETE auf Papierkorb-Eintrag) – laut Spec nach dem Merge live prüfen.

## Nachtrag Runde 2 (Rückgabe aus der Abnahme)

- **Befund S-29 / EC-7 behoben:** `get_token` entfernt im Fehlerfall neben dem Passwort auch token-artige Werte aus API-Meldung und innerer Meldung: JSON-Felder (`token`, `key`, `api_key`, `access`, `refresh`, `secret`, `password`, `session`, … – Groß-/Kleinschreibung egal), Formularfelder (`token=…`) und `Authorization`/`Bearer`-Werte. Auch ein durch die Kürzung abgeschnittener Wert wird entfernt.
- Neue Tests: 8 Varianten von Fehler-Bodys (u. a. genau `{"password":"Geheim-123!","token":"abc123secret"}`), nicht-geheime Felder bleiben lesbar, Token an der Kürzungsgrenze.
- Gesamt: 1246 Tests grün.

## Nachtrag Runde 3 (Review zu PR #188)

- **AK-7 bei Belegen:** `InvoiceQuery.FieldQuery` fragt jetzt `_deletedBy` ab; `delete_invoice` erkennt den Papierkorb nach dem Nachlesen. Test: `GetInvoice_FieldQuery_RequestsDeletedByField` (Infrastructure).
- **EC-7, erst schwärzen, dann kürzen:** `get_token` übergibt seine Schwärzung an `ToolError.Format`; Meldung und `Cause:` werden vor der Kürzung bereinigt. Test mit einem Passwort, das über die 500-Zeichen-Grenze reicht (Meldung und innere Meldung). Der Zwei-Faktor-Code wird ebenfalls geschwärzt.
- **Login bei 401/403:** `get_token` meldet `Authentication failed (HTTP <code>). Please check username and password.`
- Zusätzlich: `Truncate` trennt kein Surrogatpaar mehr und wirft bei `null` `ArgumentNullException`; Warnung in `CheckSettlementAsync` nutzt `ToolError.Describe`; `VerifiedDelete.StateOf` ohne verschachtelten Bedingungsausdruck.
- Gesamt: 1254 Tests grün.

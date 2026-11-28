# Design: US-0076 VerifiedDelete für alle delete_*-Tools und einheitliches Fehlerformat

## Ansatz
Alle Fehlertexte der MCP-Tools entstehen an **einer** Stelle im Server (`ToolError`). `VerifiedDelete` (aus US-0073) nutzt denselben Baustein und wird von allen 22 `delete_*`-Tools aufgerufen. Domain, Infrastructure und die Schnittstelle des API-Clients bleiben unverändert.

## A) Bausteine
- **`ToolError` (Server, neu):**
  - `Describe(ex)` → `HTTP <code>: <Typ>: <Meldung>[ Cause: <innere Meldung>]`
    - `HTTP <code>: ` nur, wenn ein Code bekannt ist (Eigenschaft der `HttpRequestException` oder `HTTP nnn` im Text) und nicht schon in der Meldung steht (AK-10).
    - Meldung > 500 Zeichen → nach 500 Zeichen abgeschnitten + `… (truncated)` (AK-12).
    - Innere Meldung nur, wenn nicht leer und nicht schon in der äußeren Meldung enthalten (AK-11).
    - 401/403 (`UnauthorizedAccessException` des API-Clients, deutscher Text) → englisch aus dem Code gebildet: `Authentication failed (HTTP <code>). Please check the API token.` (EC-5).
  - `Format(vorgang, ex)` → `ERROR: <Vorgang> API error: <Describe>` (AK-8).
  - `Operation`-Vorlagen: `List(resources)`, `Load(Resource, id)`, `Create(resource)`, `Update(Resource, id)` (AK-9).
  - `IsReported(ex, ct)` → Filter für `catch … when`: Abbruch durch den Aufrufer wird weitergereicht (AK-15), alles andere wird gemeldet (AK-16).
- **`VerifiedDelete` (erweitert):**
  - Erfolg → Erfolgstext des Tools unverändert, kein Nachlesen (AK-1). `DeleteTarget` bekommt dafür einen optionalen eigenen Erfolgstext (z. B. „moved to the wastebasket“).
  - 401/403 → kein Nachlesen (AK-5).
  - 404 + nicht gefunden → `<Resource> does not exist (nothing to delete).` (AK-6).
  - Fehler + weg/Papierkorb → Erfolgstext + `Note: …` (AK-2, AK-7); noch da → AK-3; Lesen scheitert → AK-4.
  - Das Nachlesen der Tools liefert „existiert noch“ nur, wenn der Datensatz gefunden wurde **und** kein Lösch-Kennzeichen (`_deletedBy`) hat. Betroffen: Invoice, Booking, Lending, InventoryObject, InventoryObjectGroup.
- **Tools:** Alle `catch`-Blöcke rufen `ToolError.Format(...)` mit der Vorgangs-Vorlage auf. `get_invoice`, `get_contact_details`, `create_contact_details`, `update_contact_details` und `list_contact_details` bekommen eine Fehlerbehandlung. Eingabeprüfungen (`ERROR: Invalid date …` usw.) bleiben unverändert (AK-13).
- **`get_*`-Tools:** 404 → `<Resource> with ID <n> not found.` (AK-14); `get_custom_tax_rate` nutzt einheitlich „Custom tax rate“.
- **`get_token`:** Fehlertext wird zusätzlich von Benutzername/Passwort bereinigt (EC-7).

## B) Datenmodell
Keins.

## C) Tech-Entscheidungen
- Ein Helfer für alle Fehlertexte → ein Format, ein Ort für Tests.
- Englische 401/403-Meldung im Server statt Änderung des API-Clients (Client bleibt unverändert).
- Papierkorb über das vorhandene Feld `DeletedBy` der Entities erkennen; kein zusätzlicher API-Aufruf.

## D) Abhängigkeiten
Keine neuen Pakete.

## E) Backend nötig?
Nein, reine Logik im MCP-Server.

## Tests
- `ToolErrorTests`: Format, Statuscode-Regeln, Cause, Kürzung, leere Meldung, 401/403, Abbruch.
- `DeleteVerificationTests`: AK-1 bis AK-7 gegen `VerifiedDelete`, Papierkorb-Test je Ressource mit `DeletedBy`, 404-Fall für alle `delete_*`-Tools per Reflection.
- `ToolErrorFormatTests`: Reflection über **alle** Tools mit werfendem Client → Antwort beginnt mit `ERROR:` (bzw. AK-2/AK-6 bei delete), kein `\nInner:`; Abbruch wird weitergereicht.
- Bestehende Tests auf das neue Format angepasst.

# MCP-easyVerein – Projektregeln

## Projekt

Lokaler MCP-Server (Model Context Protocol) zur Anbindung der easyVerein API.
Lizenz: MIT.

## Sprache

- Code, Commits und technische Dokumentation: **Deutsch oder Englisch** nach Kontext
- User Stories und Issue-Kommunikation: **Deutsch**

## Branch-Strategie (GitHub Flow)

- `main` ist immer stabil und deploybar
- Für jede User Story / jedes Issue einen Feature-Branch erstellen
- Namenskonvention: `feature/US-XXXX-kurzbeschreibung` oder `fix/kurzbeschreibung`
- Änderungen über Pull Requests in `main` integrieren
- Feature-Branches nach Merge löschen

## User Stories

- Jede User Story wird als GitHub Issue **und** als Markdown-Dokument unter `easyVerein_Vault/001 User Stories/` gepflegt
- Dateiname: `XXX-kurzbeschreibung.md` (z.B. `001-easyverein-mcp-server.md`)
- Issue und Dokument sind **gegenseitig verlinkt**
- Format:
  - **Als** [Rolle], **möchte ich** [Funktion], **damit** [Nutzen]
  - Akzeptanzkriterien als Checkliste
  - Aufgaben
  - Technische Hinweise
- Issue-Titel: `US-XXXX Kurzbeschreibung`
- Bei neuen User Stories: iterativ Fragen stellen, um Akzeptanzkriterien zu erfassen

## TDD (Test-Driven Development)

- Jede Funktionalität wird nach dem Red-Green-Refactor-Zyklus entwickelt
- Tests werden **vor** der Implementierung geschrieben
- Mindest-Code-Coverage: **70%**
- CI/CD-Pipeline prüft Tests und Coverage vor Merge
- Pre-Commit Hooks führen Tests vor jedem Commit aus

## Commit-Nachrichten

- Präfix: `docs:`, `feat:`, `fix:`, `refactor:`, `test:`, `chore:`
- Kurze, aussagekräftige Beschreibung auf Deutsch oder Englisch
- Bei Bezug zu Issues: `Verlinkt mit GitHub Issue #X`

## Code-Konventionen

- Alle Members (inkl. private) müssen englische XML-Dokumentationskommentare (`/// <summary>`) haben

## Architektur

### Technologie-Stack

- **Sprache:** C# / .NET 8.0
- **MCP SDK:** ModelContextProtocol v1.2.0 (Stdio-Transport)
- **Testing:** xUnit 2.4.2, Moq 4.20.72, coverlet
- **CI/CD:** GitHub Actions (Matrix: ubuntu-latest, windows-latest, macos-latest gemäß README-Plattformliste) + Nightly Build (veröffentlicht Artefakte für Linux, Windows, macOS)
- **Container:** Docker (SDK 8.0 → Runtime 8.0-alpine)

### Clean Architecture (4 Schichten)

1. **Domain** (`MCP.EasyVerein.Domain`) — Entities, Interfaces, Value Objects (keine externen Abhängigkeiten)
2. **Application** (`MCP.EasyVerein.Application`) — Konfiguration (CLI/Env/Defaults)
3. **Infrastructure** (`MCP.EasyVerein.Infrastructure`) — EasyVereinApiClient (HTTP), Query-Builder
4. **Server** (`MCP.EasyVerein.Server`) — MCP-Tools, DI-Setup, Program.cs

### Muster für neue Endpoints

Neue Endpoints folgen immer dem gleichen Ablauf:
1. Domain-Entity + Fields-ValueObject anlegen
2. `IEasyVereinApiClient`-Interface erweitern
3. `EasyVereinApiClient`-Implementierung + Query-Builder
4. Server-Tool-Klasse mit MCP-Attributen
5. Tool in `Program.cs` registrieren (`.WithTools<T>()`)

### Konfiguration (Priorität)

1. CLI-Parameter (`--api-key`, `--api-url`, `--api-version`)
2. Umgebungsvariablen (`EASYVEREIN_API_KEY`, `EASYVEREIN_API_URL`, `EASYVEREIN_API_VERSION`)
3. Defaults (URL: `https://easyverein.com/api`, Version: `v2.0`)

### API-Versionen

Unterstützt: v1.4, v1.5, v1.6, v1.7, v2.0 (Default: v2.0)

## Projektstatus

### Implementierte Endpoints (26)

| Endpoint            | User Story | MCP-Tools                                                |
|---------------------|------------|----------------------------------------------------------|
| Member              | US-0001    | list, get, create, update (PATCH), delete                |
| ContactDetails      | US-0001, US-0073 | list, get, create, update (PATCH), delete |
| Invoice             | US-0001, US-0061, US-0072, US-0073 | list, get, create, update (PATCH), delete, create_receipt |
| Event               | US-0001    | list, get, create, update (PATCH), delete                |
| Booking             | US-0009    | list, get, create, update (PATCH), delete                |
| Calendar            | US-0014    | list, get, create, update (PATCH), delete                |
| Announcement        | US-0010    | list, get, create, update (PATCH), delete                |
| BankAccount         | US-0011    | list, get, create, update (PATCH), delete                |
| BillingAccount      | US-0012    | list, get, create, update (PATCH), delete                |
| BookingProject      | US-0013    | list, get, create, update (PATCH), delete                |
| ChairmanLevel       | US-0015    | list, get, create, update (PATCH), delete                |
| ContactDetailsGroup | US-0016    | list, get, create, update (PATCH), delete                |
| ContactDetailsLog   | US-0017    | list, get, create, update (PATCH), delete                |
| CustomField         | US-0018    | list, get, create, update (PATCH), delete                |
| CustomFieldCollection | US-0019  | list, get, create, update (PATCH), delete                |
| CustomFilter        | US-0020    | list, get, create, update (PATCH), delete                |
| CustomTaxRate       | US-0021    | list, get, create, update (PATCH), delete                |
| DosbSport           | US-0022    | list, get (nur lesend – API erlaubt kein Schreiben)      |
| FeatureRequest      | US-0023    | list, get, create, vote (öffentliches Ideen-Board; kein Update/Delete) |
| Forum               | US-0024    | list, get, create, update (PATCH), delete (endgültig, kein Papierkorb) |
| GetToken            | US-0025    | get_token (Login mit Zugangsdaten; Token nur maskiert, SENSITIVE) |
| InvoiceItem        | US-0028    | list, get, create, update (PATCH), delete                |
| InventoryObject     | US-0026, US-0063 | list, get, create (pieces Pflicht, liest nach POST neu), update (PATCH), delete (Papierkorb); Gruppenzuordnung per ID |
| InventoryObjectGroup | US-0027   | list, get, create, update (PATCH), delete (Papierkorb)   |
| Lending             | US-0029    | list, get, create, update (PATCH), delete (Papierkorb)   |
| AccountingPlan      | US-0035    | list, get, update (Konten frei-/abschalten per add/remove-IDs); kein create/delete (ein Plan je Verein) |

### Fehlerformat der Tools (US-0076)

- Alle Fehlertexte entstehen über `ToolError` (Server): `ERROR: <Vorgang> API error: HTTP <code>: <Typ>: <Meldung>[ Cause: <innere Meldung>]`. Vorlagen: `ToolError.List/Load/Create/Update`; Meldungen über 500 Zeichen werden gekürzt (`… (truncated)`); 401/403 englisch (`Authentication failed (HTTP <code>). Please check the API token.`).
- `catch (Exception ex) when (ToolError.IsReported(ex, ct))` – Abbruch durch den Aufrufer wird weitergereicht.
- Alle 22 `delete_*`-Tools nutzen `VerifiedDelete`: Fehler → Nachlesen; weg oder im Papierkorb (`DeletedBy` gesetzt) → Erfolg + `Note:`; 404 + nicht gefunden → `<Resource> does not exist (nothing to delete).`; noch da → `ERROR: … was not deleted and still exists.`
- `get_*` bei 404 → `<Resource> with ID <n> not found.` (ohne `ERROR:`).

### Antwortformat der Tools (US-0064)

- Alle Tool-Antworten laufen über `ToolJson` (Server): kompaktes JSON, `null`-Felder entfallen, Umlaute unescaped (`UnsafeRelaxedJsonEscaping`; Ausgabe nie in HTML).
- Referenzen auf andere Ressourcen erscheinen nur als ID (`"bankAccount": 361879047`, `"relatedInvoice": [607989039]`); Details über `get_*`. Ausnahmen, die eingebettet bleiben: `Member.contactDetails`, `Event.locationObject`. String-Felder mit API-Ressourcen-URL (`…/api/vX.Y/<ressource>/<id>`, z. B. `bookingProject`, `org`) werden ebenfalls als ID geschrieben; Datei-/Bildlinks bleiben.
- `list_*`-Tools: optionale Parameter `limit` (Default 50, max. 100) und `page` (ab 1); Antwort `{"items": [...], "totalCount": n, "hasMore": bool, "page": p, "limit": l}`. easyVerein paginiert über `page` (ignoriert `offset`!) und liefert in v2.0 kein `count`: `totalCount` steht nur auf der letzten Seite (berechnet) bzw. bei v1.x.
- `IEasyVereinApiClient.List*Async` nehmen optional `PageRequest paging` und liefern `PagedResult<T>` (implementiert `IReadOnlyList<T>`); ohne `paging` werden alle Seiten geholt.

### HTTP-Methoden in der easyVerein API v1.7

- **PATCH** (partielles Update): Alle 53 Ressourcen unterstützen PATCH
- **PUT** (vollständiges Ersetzen): 28 Ressourcen unterstützen zusätzlich PUT
- **Nur PATCH** (kein PUT): booking-project, contact-details-log, custom-field-collection, custom-filter, custom-tax-rate, dosb-sport, invoice-item, organization-settings, organization-token, pass, pass-field, pass-template, passcreator-integration, protocol-upload, task-comment, voting, voting-question, wastebasket
- Unsere MCP-Tools nutzen ausschließlich **PATCH** (`HttpClient.PatchAsync`) für Updates

### Nächste anstehende Endpoints

- Weitere: siehe offene Issues

### Teststruktur

- **Domain.Tests** — Entity- und Value-Object-Tests (181)
- **Application.Tests** — Konfigurationsauflösung (13)
- **Infrastructure.Tests** — HTTP-Client mit gemocktem HttpMessageHandler (257)
- **Server.Tests** — Tool- und Prompt-Tests (785)
- **Gesamt: 1236 Tests**

### Laufender MCP-Server blockiert den Build

Der über `.mcp.json` gestartete Server sperrt `src/*/bin` — `dotnet test` bricht dann **nur** für `Server.Tests` mit `MSB3027`/`MSB3021` ab. Abhilfe ohne Prozess-Kill: `dotnet test --artifacts-path <temp-verzeichnis>`.

## Repository

- Owner: `RalfGuder`
- Repo: `MCP-easyVerein`

## Daily Notes

Projektnotizen werden unter `easyVerein_Vault/006 Daily Notes/YYYY-MM-DD.md` abgelegt (Markdown, Obsidian-kompatibel). Beim Tagesabschluss: Status, gemergeter PRs, neue Buchungsregeln, identifizierte Bugs, nächste Schritte zusammenfassen.

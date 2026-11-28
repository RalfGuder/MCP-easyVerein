# US-0076: Alle Tools – VerifiedDelete für delete_* und einheitliches Fehlerformat

**Status:** Planned
**Erstellt:** 2026-11-28
**Issue:** #185 (Story-Issue: #182)

## Abhängigkeiten
- US-0073 (gemergt mit #177): `VerifiedDelete` und `DeleteTarget` gibt es bereits für `delete_invoice` und `delete_contact_details`.
- US-0072 (gemergt mit #176): Eingabeprüfung von `kind`/`paymentInformation` liefert schon `ERROR:`-Meldungen.

## Ausgangslage
- Nur `delete_invoice` und `delete_contact_details` lesen nach einem API-Fehler beim Löschen nach und melden den tatsächlichen Zustand. Die übrigen 20 `delete_*`-Tools melden `ERROR: <Typ>: <Meldung>\nInner: …`, ohne nachzulesen.
- Das Format `ERROR: <Typ>: <Meldung>\nInner: …` steht in rund 110 `catch`-Blöcken. Es nennt nicht, welcher Vorgang fehlschlug, und hängt die innere Meldung auch dann an, wenn sie leer ist oder nur wiederholt.
- `get_invoice`, `get_contact_details` und `create_contact_details` fangen Fehler gar nicht ab. Bei einem API-Fehler kommt die generische MCP-Meldung `An error occurred invoking '…'`.
- Bei 404 auf DELETE meldet `delete_invoice` heute „has been deleted“ mit Hinweis, auch wenn die ID nie existiert hat.
- Live-Prüfung vom 2026-11-28: Ein gelöschter Beleg-Entwurf liegt im Papierkorb; `get_invoice` liefert danach „not found“.

## User Stories
- Als Kassenwart oder Vorstand, der per MCP Datensätze löscht, möchte ich eine Rückmeldung, die dem tatsächlichen Zustand entspricht, damit ich nicht selbst nachprüfen oder doppelt löschen muss.
- Als LLM-Agent möchte ich bei jedem Tool Fehler im selben Format mit Vorgang, Statuscode und Meldung bekommen, damit ich dem Nutzer den Grund nennen und entscheiden kann, ob ein erneuter Versuch sinnvoll ist.
- Als LLM-Agent möchte ich erkennen, wenn eine ID beim Löschen gar nicht existierte, damit ich einen Tippfehler in der ID bemerke.

## Außerhalb des Umfangs
- Neue MCP-Tools für den Papierkorb (auflisten, wiederherstellen, endgültig löschen).
- Eine Vorab-Prüfung vor dem DELETE (z. B. „liegt schon im Papierkorb“); das Tool ruft DELETE wie bisher direkt auf.
- Fehler als strukturiertes JSON; Fehler bleiben Text mit dem Präfix `ERROR: `.
- Übersetzung der Tool-Antworten oder Ressourcendateien (en/de); Tool-Antworten bleiben englisch.
- Änderungen an Tool- und Parameter-Beschreibungen (`[Description]`) und an den MCP-Prompts.
- Änderungen am Erfolgsfall von list/get/create/update (Antwortformat nach US-0064 bleibt).

## Akzeptanzkriterien

### Löschen (`delete_*`)
- [ ] AK-1: Angenommen eines der 22 `delete_*`-Tools wird aufgerufen und die API antwortet auf DELETE mit Erfolg (2xx, mit oder ohne Body), dann meldet das Tool seinen heutigen Erfolgstext unverändert (z. B. `Booking with ID 5 has been deleted.` oder `Lending with ID 5 has been moved to the wastebasket.`) und liest nicht nach.
- [ ] AK-2: Angenommen DELETE schlägt fehl (Fehlerstatus außer 404, Timeout oder Netzwerkfehler) und das anschließende Lesen ergibt „nicht gefunden“ oder einen Datensatz im Papierkorb, wenn ein `delete_*`-Tool aufgerufen wird, dann meldet das Tool seinen Erfolgstext und hängt `Note: the API reported an error while deleting (…), but re-reading shows it no longer exists.` an; die Klammer nennt Statuscode (falls bekannt) und Meldung.
- [ ] AK-3: Angenommen DELETE schlägt fehl und der Datensatz ist beim Lesen noch vorhanden und nicht im Papierkorb, dann beginnt die Antwort mit `ERROR: <Resource> was not deleted and still exists.` und nennt danach den API-Fehler im Format von AK-8.
- [ ] AK-4: Angenommen DELETE schlägt fehl und auch das Lesen schlägt fehl, dann beginnt die Antwort mit `ERROR: It is unclear whether <Resource> was deleted.` und nennt beide Fehler.
- [ ] AK-5: Angenommen DELETE scheitert an der Anmeldung (401 oder 403), dann liest das Tool nicht nach und antwortet `ERROR: <Resource> was not deleted. Authentication failed (HTTP <code>). Please check the API token.` – vollständig englisch.
- [ ] AK-6: Angenommen DELETE antwortet mit 404 und das Lesen ergibt „nicht gefunden“, dann antwortet das Tool `<Resource> does not exist (nothing to delete).` – ohne `ERROR:` und ohne „has been deleted“. Das gilt auch für `delete_invoice` und `delete_contact_details` und ersetzt EC-1 aus US-0073.
- [ ] AK-7: Angenommen der Datensatz liegt beim Lesen nach einem DELETE-Fehler im Papierkorb (die API liefert ihn mit gesetztem Lösch-Kennzeichen, z. B. `_deletedBy`), dann gilt er als gelöscht (Verhalten nach AK-2). Für jede Ressource, deren GET Papierkorb-Einträge zurückliefert, gibt es einen Test.

### Fehlerformat (alle Tools)
- [ ] AK-8: Angenommen ein beliebiges Tool (list, get, create, update, delete und Sonderfunktionen wie `create_receipt`, `vote_feature_request`, `get_token`, `update_accounting_plan`) bekommt vom API-Client eine Exception, wenn es aufgerufen wird, dann beginnt die Antwort mit `ERROR: ` und folgt dem Aufbau `ERROR: <Vorgang>. API error: HTTP <code>: <Typ>: <Meldung>`.
- [ ] AK-9: Der Vorgang folgt einer festen Vorlage je Art: `Could not list <resources>.`, `Could not load <Resource> with ID <n>.`, `Could not create <resource>.`, `Could not update <Resource> with ID <n>.`; Sonderfunktionen nennen ihren Vorgang in einem kurzen Satz derselben Form (z. B. `Could not create receipt for booking <n>.`).
- [ ] AK-10: Angenommen der Statuscode ist unbekannt (z. B. Netzwerkfehler) oder steht schon in der Meldung, dann entfällt `HTTP <code>: `.
- [ ] AK-11: Angenommen die innere Exception hat eine Meldung, die nicht leer ist und nicht schon in der äußeren Meldung vorkommt, dann wird sie als ` Cause: <Meldung>` angehängt; sonst entfällt sie. Der Anhang `\nInner: …` kommt in keiner Antwort mehr vor.
- [ ] AK-12: Angenommen die API-Meldung ist länger als 500 Zeichen (z. B. eine HTML-Fehlerseite), dann wird sie nach 500 Zeichen abgeschnitten und mit `… (truncated)` markiert.
- [ ] AK-13: Angenommen ein Tool lehnt eine Eingabe ab (z. B. ungültiges Datum, unbekannter `kind`, zu langer Name), dann beginnt die Antwort weiter mit `ERROR: ` und behält ihren heutigen Text.
- [ ] AK-14: Angenommen ein `get_*`-Tool bekommt von der API 404, dann antwortet es ohne `ERROR:` mit `<Resource> with ID <n> not found.`; alle `get_*`-Tools nutzen diesen Satzbau.
- [ ] AK-15: Angenommen der Aufrufer bricht den Tool-Aufruf ab (CancellationToken), dann wird der Abbruch weitergereicht und keine Meldung erzeugt.
- [ ] AK-16: Angenommen der API-Client wirft bei einem beliebigen Tool eine Exception, dann liefert kein Tool die generische MCP-Meldung `An error occurred invoking '…'`; ein Test ruft per Reflection jedes Tool mit einem werfenden Client auf und erwartet eine Antwort, die mit `ERROR:` beginnt (bei `delete_*` alternativ eine Antwort nach AK-2 oder AK-6).

## Edge Cases
- EC-1: DELETE auf einen Datensatz, der schon im Papierkorb liegt → kein Vorab-Check; das Tool meldet, was DELETE und gegebenenfalls das Nachlesen ergeben. Was easyVerein dabei tut (endgültig löschen, 404, Fehler), ist eine offene Frage.
- EC-2: DELETE antwortet mit 404, das Lesen findet den Datensatz aber (außerhalb des Papierkorbs) → `ERROR: … was not deleted and still exists.` nach AK-3.
- EC-3: DELETE antwortet mit 404 und das Lesen schlägt fehl → `ERROR: It is unclear whether …` nach AK-4.
- EC-4: Timeout beim DELETE → Nachlesen entscheidet nach AK-2 bis AK-4; ohne Statuscode nach AK-10.
- EC-5: 401/403 bei list/get/create/update → `ERROR: <Vorgang>. API error: …` nach AK-8, Meldung englisch (`Authentication failed (HTTP <code>). Please check the API token.`).
- EC-6: Leere API-Meldung (z. B. 500 ohne Body) → `ERROR: <Vorgang>. API error: HTTP 500: <Typ>: ` ohne weiteren Text, kein Absturz.
- EC-7: `get_token` schlägt fehl → die Antwort enthält weder Passwort noch Token, auch nicht gekürzt oder in der inneren Meldung.

## Technische Anforderungen
- Keine Aufrufe der echten easyVerein-API in Tests; Antworten werden gemockt (2xx, 401, 403, 404, 500 mit JSON/HTML/leerem Body, Timeout, Netzwerkfehler, Abbruch).
- Fehlertexte enthalten nie API-Schlüssel, Token oder Passwörter.
- Mindest-Coverage 70 % bleibt erfüllt; die bestehenden Tests werden an das neue Format angepasst.

## Offene Fragen
- [ ] Liefert ein GET für Datensätze im Papierkorb je Ressource 404 (wie bei `invoice`) oder den Eintrag mit Lösch-Kennzeichen (vermutlich `inventory_object`, `inventory_object_group`, `lending`, `booking`)? Nach dem Merge live prüfen.
- [ ] Was tut easyVerein bei DELETE auf einen Datensatz, der schon im Papierkorb liegt (EC-1)? Nach dem Merge live prüfen, nur mit eigenem Testdatensatz.

## Product Decisions
- Alle 22 `delete_*`-Tools lesen nach einem DELETE-Fehler nach: Die Rückmeldung soll überall dem tatsächlichen Zustand entsprechen, nicht nur bei Belegen und Kontaktdaten (Folge aus US-0073). (2026-11-28)
- Jedes Tool behält seinen heutigen Erfolgstext, auch „moved to the wastebasket“: Im Erfolgsfall ändert sich für Aufrufer nichts. (2026-11-28)
- Ein Datensatz im Papierkorb gilt beim Nachlesen als gelöscht: Aus Sicht des Nutzers ist er weg, und ein ERROR wäre irreführend. (2026-11-28)
- 404 beim Löschen meldet „does not exist (nothing to delete)“ ohne ERROR: Der Zielzustand ist erreicht, aber „has been deleted“ wäre falsch und verdeckt Tippfehler in der ID. Ersetzt EC-1 aus US-0073. (2026-11-28)
- 404 bei `get_*` bleibt „not found“ ohne ERROR: Nicht gefunden ist ein normales Ergebnis, passend zur 404-Meldung beim Löschen. (2026-11-28)
- Kein Vorab-Check vor dem DELETE: kein zusätzlicher API-Aufruf im Normalfall; das Verhalten der API bei Papierkorb-Einträgen wird zuerst live geklärt. (2026-11-28)
- Einheitliches Fehlerformat nach dem Muster von `VerifiedDelete` mit fester Vorgangs-Vorlage je Art: Aufrufer erkennen auf einen Blick, was fehlschlug; der Exception-Typ allein reicht nicht. (2026-11-28)
- Innere Meldung nur, wenn sie neue Information enthält; API-Meldung auf 500 Zeichen gekürzt: Antworten bleiben für ein LLM lesbar, ohne Ursachen wie Netzwerkfehler zu verlieren. (2026-11-28)
- Eine Story statt zwei: Löschverhalten und Fehlerformat hängen am selben Helfer; getrennt entstünden zwei Formate nebeneinander. (2026-11-28)
- Fehler bleiben Text (kein JSON) und englisch: keine Schnittstellenänderung für Aufrufer, die auf `ERROR:` prüfen. (2026-11-28)

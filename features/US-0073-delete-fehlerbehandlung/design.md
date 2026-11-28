# Design: US-0073 delete_invoice/delete_contact_details – Rückmeldung entspricht dem Zustand

## Ansatz
Die beiden Tools `delete_invoice` und `delete_contact_details` bekommen eine gemeinsame Fehlerbehandlung mit Nachlesen. Domain und Schnittstelle des API-Clients bleiben gleich; im API-Client wird nur der Statuscode zusätzlich an der Fehlermeldung mitgegeben.

## A) Bausteine
- **Gemeinsamer Lösch-Ablauf (Server):** ein kleiner Helfer, den beide Tools nutzen:
  1. Löschen aufrufen. Klappt es → Erfolgsmeldung wie bisher (AK-1, AK-2).
  2. Schlägt das Löschen fehl (Fehlerstatus, Timeout, sonstige Exception) → den Datensatz neu lesen:
     - „nicht gefunden“ → Erfolgsmeldung plus `Note:` mit Statuscode (falls vorhanden) und Meldung der API (AK-3, EC-1 mit 404, EC-3).
     - noch vorhanden → `ERROR:` „nicht gelöscht, existiert noch“ mit Statuscode und Meldung (AK-4).
     - Lesen scheitert ebenfalls → `ERROR:` „unklar, ob gelöscht“ mit beiden Fehlern (AK-5).
  3. Abbruch durch den Aufrufer (CancellationToken) → kein Nachlesen, keine Erfolgsmeldung, der Abbruch wird weitergereicht (EC-2).
- **API-Client:** Die bei Fehlerstatus geworfene `HttpRequestException` trägt den Statuscode zusätzlich als Eigenschaft; der Text bleibt unverändert. Bei 401/403 steht der Code wie bisher im Text.
- **Andere `delete_*`-Tools:** bleiben unverändert (fangen schon ab und liefern `ERROR: …`). Ein Test ruft alle `delete_*`-Tools mit werfendem Client auf und sichert AK-7 ab.

## B) Datenmodell
Keins. Es wird nichts gespeichert.

## C) Tech-Entscheidungen
- **Nachlesen statt Statuscode raten:** Nur ein erneutes Lesen sagt sicher, ob der Datensatz weg ist (Product Decision, Lehre aus PR #131).
- **Ein Helfer für beide Tools:** gleicher Wortlaut, ein Ort für Tests.
- **Statuscode als Eigenschaft der Exception:** saubere Quelle für den Hinweis; fehlt er (z. B. Timeout), entfällt die Statusangabe.

## D) Abhängigkeiten
Keine neuen Pakete.

## E) Backend nötig?
Nein, reine Logik im MCP-Server.

## Tests
- Server.Tests (gemockter `IEasyVereinApiClient`): Erfolg, Fehler + nicht gefunden (500, 404, Timeout), Fehler + noch vorhanden, Fehler + Lesen scheitert, Abbruch – je für Invoice und ContactDetails; AK-7 über alle `delete_*`-Tools per Reflection.
- Infrastructure.Tests (gemockter `HttpMessageHandler`): DELETE mit 204 ohne Body, 200 mit leerem/Nicht-JSON-Body wirft nicht; 500 liefert Statuscode an der Exception.

## Decision Log
- Alternative: Nur `try/catch` wie bei den anderen Tools → verworfen, weil der Nutzer dann bei gelöschtem Beleg fälschlich `ERROR` sieht (Ursache von #167).
- Alternative: Nachlesen auch für alle anderen `delete_*`-Tools → außerhalb des Umfangs der Spec.

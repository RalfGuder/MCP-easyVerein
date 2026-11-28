# US-0074: create_invoice/update_invoice – Rechnungs- und Leistungsdatum setzen

**Status:** Planned
**Erstellt:** 2026-11-28
**Issue:** #172

## Abhängigkeiten
- Keine. Verträgt sich mit US-0072 (gleiche Tools, andere Parameter).
- Folge-Story US-0075 (PDF-Upload per API) baut darauf auf; erst beide zusammen machen die Belegerfassung ohne Browser möglich.

## Ausgangslage
Bei der Belegerfassung (Kassenbons, 2026-11-28: Belege 579–598) legt der Agent den Entwurf und die Positionen per API an. Rechnungsdatum und Leistungsdatum lassen sich aber nicht setzen: `create_invoice` und `update_invoice` haben dafür keine Parameter, jeder Entwurf bekommt das heutige Datum. Datum (und PDF) werden deshalb in Chrome nachgetragen, was je Beleg rund zehn Browser-Aktionen kostet und beim Speichern neue IDs erzeugt. Das Domain-Modell kennt die API-Felder bereits: `date` (Rechnungsdatum) und `dateItHappend` (Liefer-/Leistungsdatum).

## User Stories
- Als Kassenwart, der Kassenbons per MCP erfasst, möchte ich Rechnungs- und Leistungsdatum direkt beim Anlegen angeben, damit der Beleg das Datum des Bons trägt, ohne dass ich die Oberfläche öffne.
- Als Kassenwart möchte ich das Datum eines Entwurfs nachträglich korrigieren können.
- Als LLM-Agent möchte ich eine klare Warnung, wenn ein Datum nicht übernommen wurde, damit ich dem Nutzer keinen falschen Stand melde.

## Außerhalb des Umfangs
- PDF-/Datei-Upload zum Beleg (US-0075)
- Datum für `create_receipt` (setzt das Datum schon aus der Buchung)
- Weitere Datumsfelder (`dateSent`, `_deleteAfterDate`, Fälligkeit, Angebots-Gültigkeit)
- Änderung des Datums finalisierter Belege auf anderem Weg (Storno, Neuanlage)

## Akzeptanzkriterien
- [ ] AK-1: Angenommen `tools/list` wird abgerufen, dann haben `create_invoice` und `update_invoice` je zwei optionale Parameter `date` (Rechnungsdatum) und `dateItHappend` (Liefer-/Leistungsdatum), jeweils beschrieben mit Format `YYYY-MM-DD`.
- [ ] AK-2: Angenommen `create_invoice` wird mit `date: "2026-09-18"` und `dateItHappend: "2026-09-17"` aufgerufen, dann sendet das Tool beide Felder mit diesen Kalendertagen an die API, und der angelegte Beleg trägt sie.
- [ ] AK-3: Angenommen `create_invoice` wird nur mit `date: "2026-09-18"` aufgerufen, dann sendet das Tool `date` und `dateItHappend` jeweils mit 2026-09-18.
- [ ] AK-4: Angenommen `create_invoice` wird nur mit `dateItHappend` aufgerufen, dann sendet das Tool nur `dateItHappend`; `date` bleibt beim Standard der API.
- [ ] AK-5: Angenommen `create_invoice` wird ohne beide Parameter aufgerufen, dann verhält es sich wie bisher (kein Datumsfeld im Request).
- [ ] AK-6: Angenommen `update_invoice` wird für einen Entwurf nur mit `date` aufgerufen, dann enthält der PATCH-Body nur `date`; `dateItHappend` wird nicht gesendet und bleibt unverändert.
- [ ] AK-7: Angenommen `update_invoice` wird mit `date` und/oder `dateItHappend` aufgerufen, dann liest das Tool den Beleg nach dem PATCH neu ein. Weicht ein angegebenes Datum vom neu gelesenen Wert ab, endet die Antwort mit einer Zeile, die mit `WARNING:` beginnt, das betroffene Feld, den gewünschten und den tatsächlichen Wert nennt und erklärt, dass das Datum bei finalisierten Belegen nur in der easyVerein-Oberfläche bzw. per Neuanlage geändert werden kann.
- [ ] AK-8: Angenommen `update_invoice` setzt ein Datum und das neu gelesene Datum stimmt überein, dann enthält die Antwort das Rechnungs-JSON ohne Datums-WARNING.
- [ ] AK-9: Angenommen `date` oder `dateItHappend` hat kein gültiges Format (z. B. `"18.09.2026"`, `"2026-02-30"`, `"gestern"`), wenn `create_invoice` oder `update_invoice` aufgerufen wird, dann ruft das Tool die API nicht auf und antwortet mit `ERROR:`, das den Parameter, den Wert und das erwartete Format `YYYY-MM-DD` nennt.
- [ ] AK-10: Angenommen der Server läuft in einer anderen Zeitzone als Europe/Berlin, wenn ein Datum gesetzt und wieder gelesen wird, dann bleibt der Kalendertag erhalten (kein Versatz um einen Tag); der Vergleich in AK-7 erfolgt auf Kalendertag-Ebene.

## Edge Cases
- EC-1: `dateItHappend` liegt vor `date` (Leistung vor Rechnung, z. B. Beleg 579: Rechnung 21.07., Leistung 12.05.) → zulässig, keine Prüfung der Reihenfolge.
- EC-2: Datum in der Zukunft → zulässig (z. B. Angebote, vordatierte Rechnungen).
- EC-3: `update_invoice` setzt das Datum und zugleich `relatedBookingIds` → beide Prüfungen nach dem Neulesen (Verrechnung nach US-0066 und Datum nach AK-7); bei Abweichungen erscheinen beide WARNING-Zeilen, das Neulesen erfolgt nur einmal.
- EC-4: Neulesen nach dem PATCH schlägt fehl → Antwort enthält das Ergebnis des PATCH und eine WARNING, dass das Datum nicht geprüft werden konnte (analog US-0066 AK-5).
- EC-5: Leerer String als Datum → wie nicht angegeben.

## Technische Anforderungen
- Keine Aufrufe der echten easyVerein-API in Tests; Request-Body und Neulesen werden über den gemockten `HttpMessageHandler` geprüft.
- WARNING-Zeilen stehen am Ende der Antwort und beginnen mit `WARNING:` (bestehende Konvention).

## Offene Fragen
- [ ] Übernimmt die API `date`/`dateItHappend` an finalisierten Belegen still nicht, oder antwortet sie mit Fehler? Nach dem Merge live an einem Testentwurf prüfen; AK-7 deckt beide Fälle ab.

## Product Decisions
- Datum und PDF-Upload getrennt: Das Datum ist ein einfaches Feld und sofort umsetzbar; der Upload-Weg der API ist unbekannt und braucht eigene Erkundung (US-0075). (2026-11-28)
- Beim Anlegen übernimmt `dateItHappend` das Rechnungsdatum, wenn es fehlt: Bei Kassenbons sind beide fast immer gleich. Beim Ändern wird nichts implizit überschrieben (PATCH-Semantik). (2026-11-28)
- Finalisierte Belege werden nicht vorab gesperrt; stattdessen Neulesen und WARNING bei Abweichung, wie bei der Verrechnung (US-0066). So gibt es keinen stillen Fehlschlag, und falls die API das Datum doch annimmt, funktioniert es. (2026-11-28)
- Nur `YYYY-MM-DD` als Eingabe: eindeutig, passt zum Format, das `create_receipt` schon nutzt. (2026-11-28)

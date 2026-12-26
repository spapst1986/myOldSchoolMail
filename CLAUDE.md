# myOldSchoolMail

E-Mail-Programm für Windows, Zielgruppe ab 60. WPF, .NET 10. Zuerst lesen: [docs/architektur.md](docs/architektur.md).

- **Einfach geht vor.** Neue Funktionen nur auf Wunsch. Keine Erinnerungen, keine Benachrichtigungen.
- Texte für Benutzer ohne Fachwörter: Deutsch per „Sie“ in `Texte.resx`, Englisch in `Texte.en.resx`, immer beide. Keine festen Texte im Code.
- Das Repo wird öffentlich: keine persönlichen Angaben, keine Zugangsdaten, auch nicht in Tests und Commits.
- Neues NuGet-Paket: Lizenz prüfen und in `THIRD-PARTY-NOTICES.txt` ergänzen.
- Schrift ab 16, normal 18 bis 20. Schaltflächen haben Symbol **und** Text und sind mindestens 40 hoch.
- Symbole nur von Lucide, Farben nur aus `Theme.xaml` (übernommen aus MyMoney2).
- Verbindungen nur verschlüsselt. Zertifikatsfehler werden nie übergangen, Passwörter nie protokolliert.
- Commit-Texte auf Deutsch. PRs als Draft öffnen und erst am Ende auf „Ready for review“ setzen, Draft-PRs bauen nicht.
- Die Velopack-Kennung in `tools/release.sh` nie auf den Namen des Datenordners ändern, sonst löscht das Deinstallieren die E-Mails.
- Dieselbe EXE läuft auch als Paket aus dem Microsoft Store ([docs/store.md](docs/store.md)): nichts nach AppData oder in die Registrierung schreiben, was bleiben soll, ohne `StorePackage.IsActive` zu beachten.
- Neue Verbindungen ins Internet oder neue gespeicherte Daten auch in `docs/datenschutz.md` eintragen.
- Änderungen am Abgleich gegen den Testserver prüfen: `tools/testserver.sh start`, dann `MOSM_TEST_SERVER=1 dotnet test`.

# myOldschoolMail

E-Mail-Programm für Windows, Zielgruppe ab 60. WPF, .NET 10. Zuerst lesen: [docs/architektur.md](docs/architektur.md).

- **Einfach geht vor.** Neue Funktionen nur auf Wunsch. Keine Erinnerungen, keine Benachrichtigungen.
- Texte für Benutzer: Deutsch, per „Sie“, ohne Fachwörter, in `Texte.resx`. Keine festen Texte im Code.
- Schrift ab 16, normal 18 bis 20. Schaltflächen haben Symbol **und** Text und sind mindestens 40 hoch.
- Symbole nur von Lucide, Farben nur aus `Theme.xaml` (übernommen aus MyMoney2).
- Verbindungen nur verschlüsselt. Zertifikatsfehler werden nie übergangen, Passwörter nie protokolliert.
- Commit-Texte auf Deutsch. PRs als Draft öffnen und erst am Ende auf „Ready for review“ setzen, Draft-PRs bauen nicht.
- Änderungen am Abgleich gegen den Testserver prüfen: `tools/testserver.sh start`, dann `MOSM_TEST_SERVER=1 dotnet test`.

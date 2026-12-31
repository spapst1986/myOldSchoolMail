<img src="assets/logo.png" width="120" alt="">

# myOldSchoolMail

[English](README.en.md)

Ein einfaches E-Mail-Programm für Windows, gemacht für Menschen ab 60: große Schrift, große Symbole,
wenige Funktionen, klare Texte.

- IMAP- und POP-Konten, Verbindung nur verschlüsselt (SSL/TLS oder STARTTLS)
- Posteingang, Gesendet, Entwürfe, Spam, Papierkorb, eigene Ordner (IMAP), Adressbuch, Suche, Anhänge, Unterschrift, Drucken mit Seitenansicht, als Standard-E-Mail-Programm für Windows wählbar
- Text beim Schreiben formatieren (fett, kursiv, Größe, Farbe, Liste) und Bilder direkt einfügen
- Spam markieren, Absender sperren und Warnung bei falschen Absendern, z. B. einer angeblichen Bank
- Eigene Banken eintragen: Das Programm warnt dann bei E-Mails aller anderen bekannten Banken
- Kalender, der nur erscheint, wenn man ihn in den Einstellungen einschaltet; ohne Erinnerungen
- Hinweis vor jedem Link, wohin er führt, und dass man sich bei Banken nie über einen Link anmelden soll
- Datensicherung in einen Ordner nach Wahl, z. B. auf einen USB-Stick, und Wiederherstellung
- Spiele, die nur erscheinen, wenn man sie einschaltet: Sudoku in vier Stufen mit Tipps, Punkten und
  Statistik, Schnapsen zu zweit, zu dritt und zu viert mit einstellbaren Hausregeln und zwei Kartenbildern (auch eigene Bilder), wählbaren Tischen und Bildern der Mitspieler,
  Mahjong für eine Person (gleiche Steine paarweise abräumen) mit 72, 108 oder 144 Steinen und je vier Legemustern
- zeigt beim Start an, wenn es eine neue Version gibt, und aktualisiert sich auf Knopfdruck
- drei Schriftgrößen, Deutsch und Englisch

Herausgeber ist [MyArea.at](https://www.myarea.at). Das Programm ist kostenlos und wurde mit künstlicher Intelligenz
(Claude von Anthropic) erstellt.

## E-Mail-Adressen

- **GMX, WEB.DE, A1, T-Online und die meisten anderen:** Adresse und Passwort genügen, bei manchen nach einer Freigabe beim Anbieter.
- **Gmail, iCloud, Yahoo:** mit einem App-Passwort. Das Programm erklärt die Schritte und öffnet die richtige Seite.
- **Outlook, Hotmail, Live, MSN:** Anmeldung im Browser bei Microsoft. Dafür fehlt noch die einmalige Registrierung:
  [docs/microsoft-anmeldung.md](docs/microsoft-anmeldung.md).

## Installation

Das Installationsprogramm `MyArea.MyOldschoolMail-win-Setup.exe` (Windows 10 oder 11, 64 Bit) von den
[Releases](https://github.com/spapst1986/myOldSchoolMail/releases) laden und starten. Es braucht keine Administratorrechte.
Die Datei ist noch nicht signiert, deshalb fragt Windows nach: „Weitere Informationen“, dann „Trotzdem ausführen“.
Beim Deinstallieren bleiben die E-Mails erhalten, sie liegen in einem eigenen Ordner.

## Noch nicht möglich

- Eigene Ordner lassen sich nicht im Programm anlegen, umbenennen oder löschen.
- Blindkopie-Empfänger (Bcc) in Entwürfen, die ein anderes Programm begonnen hat, werden nicht übernommen.
- Bei POP-Konten liegt außer dem Posteingang alles nur auf dem Computer, weil POP keine Ordner kennt.

## Entwickeln

.NET 10 SDK, Visual Studio 2026 oder die Kommandozeile:

```
dotnet build MyOldschoolMail.slnx
dotnet test MyOldschoolMail.slnx
tools/release.sh publish
```

Mit `myOldschoolMail.exe --daten C:\Test` läuft das Programm mit einem eigenen Datenordner.
Aufbau und Regeln: [docs/architektur.md](docs/architektur.md). Neue Version veröffentlichen: [docs/veroeffentlichen.md](docs/veroeffentlichen.md),
im Microsoft Store: [docs/store.md](docs/store.md).

## Fehler melden

Im Programm links unten auf „Fehler melden“ oder direkt unter [Issues](https://github.com/spapst1986/myOldSchoolMail/issues).
Meldungen sind öffentlich: bitte keine Passwörter und keine privaten E-Mails.

## Lizenz und Haftung

[MIT-Lizenz](LICENSE), © 2026 MyArea.at. Lizenzen der verwendeten Bausteine: [THIRD-PARTY-NOTICES.txt](THIRD-PARTY-NOTICES.txt).
[Datenschutzerklärung](docs/datenschutz.md). Das Programm wird ohne Gewähr angeboten. Soweit das Gesetz es erlaubt, haftet der Herausgeber nicht für Schäden durch die Verwendung.
Die Warnungen vor falschen Absendern erkennen nicht jeden Betrug.

# myOldschoolMail

Ein einfaches E-Mail-Programm für Windows, gemacht für Menschen ab 60: große Schrift, große Symbole,
wenige Funktionen, klare Texte.

- IMAP- und POP-Konten, Verbindung nur verschlüsselt (SSL/TLS oder STARTTLS)
- Posteingang, Gesendet, Entwürfe, Spam, Papierkorb, Adressbuch, Suche, Anhänge, Drucken
- Spam markieren, Absender sperren und Warnung bei falschen Absendern, z. B. einer angeblichen Bank
- Kalender, der nur erscheint, wenn man ihn in den Einstellungen einschaltet; ohne Erinnerungen
- Datensicherung in einen Ordner nach Wahl, z. B. auf einen USB-Stick, und Wiederherstellung
- drei Schriftgrößen

## E-Mail-Adressen

- **GMX, WEB.DE, A1, T-Online und die meisten anderen:** Adresse und Passwort genügen, bei manchen nach einer Freigabe beim Anbieter.
- **Gmail, iCloud, Yahoo:** mit einem App-Passwort. Das Programm erklärt die Schritte und öffnet die richtige Seite.
- **Outlook, Hotmail, Live, MSN:** Anmeldung im Browser bei Microsoft. Dafür fehlt noch die einmalige Registrierung:
  [docs/microsoft-anmeldung.md](docs/microsoft-anmeldung.md).

## Installation

`myOldschoolMail.exe` (Windows 10 oder 11, 64 Bit) in einen Ordner kopieren und starten. Eine Installation ist nicht nötig.
Die Datei ist noch nicht signiert, deshalb fragt Windows beim ersten Start nach:
„Weitere Informationen“, dann „Trotzdem ausführen“.

## Noch nicht möglich

- Eigene Ordner auf dem IMAP-Server werden nicht angezeigt. Entwürfe liegen nur auf dem Computer.

## Entwickeln

.NET 10 SDK, Visual Studio 2026 oder die Kommandozeile:

```
dotnet build MyOldschoolMail.slnx
dotnet test MyOldschoolMail.slnx
dotnet publish src/MyOldschoolMail.App -c Release -r win-x64 -o publish
```

Mit `myOldschoolMail.exe --daten C:\Test` läuft das Programm mit einem eigenen Datenordner.
Aufbau und Regeln: [docs/architektur.md](docs/architektur.md).

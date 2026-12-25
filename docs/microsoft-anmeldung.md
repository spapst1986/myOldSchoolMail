# Outlook, Hotmail und Live freischalten

Microsoft nimmt für diese Adressen seit September 2024 kein Passwort mehr an. Man meldet sich im Browser bei Microsoft an,
und das Programm bekommt einen Schlüssel. Dafür muss das Programm einmal bei Microsoft registriert sein. Das macht der
Herausgeber ein einziges Mal; Benutzer merken davon nichts.

## Einmalig registrieren

Voraussetzung ist ein Azure-Konto. Reicht die Anmeldung mit dem Microsoft-Konto nicht, legen Sie auf
<https://azure.microsoft.com/free> eines an. Microsoft fragt dabei nach Telefonnummer und Kreditkarte; die Registrierung
selbst kostet nichts.

1. <https://entra.microsoft.com> öffnen, dann **App-Registrierungen** und **Neue Registrierung**.
2. Name: `myOldSchoolMail`. Diesen Namen sehen die Benutzer bei der Anmeldung.
3. Unterstützte Kontotypen: eine Auswahl, die **persönliche Microsoft-Konten** einschließt.
4. Umleitungs-URI: Plattform **Öffentlicher Client/nativ (mobil und Desktop)**, Adresse `http://localhost`.
5. **Registrieren** anklicken und die **Anwendungs-ID (Client)** kopieren.

Ein Geheimnis (Client Secret) wird nicht gebraucht und darf nicht angelegt werden. Die Kennung selbst ist nicht geheim.
Die Bezeichnungen können auf der Seite von Microsoft leicht abweichen.

## Kennung eintragen

- **Zum Ausprobieren:** eine Textdatei `microsoft-id.txt` neben `myOldschoolMail.exe` legen, die nur die Kennung enthält.
- **Für alle:** die Kennung in `MicrosoftSignIn.DefaultClientId` eintragen und die EXE neu bauen.

## Im Postfach

Outlook.com sperrt E-Mail-Programme anfangs aus. Der Zugriff wird auf <https://outlook.live.com/mail/> unter
**Einstellungen > E-Mail > Weiterleitung und IMAP** eingeschaltet. Das Programm weist darauf hin, wenn das fehlt.

## Stand der Prüfung

Getestet ist der Ablauf gegen einen nachgestellten Anmeldeserver, noch nicht gegen Microsoft selbst.

Quellen: [App registrieren](https://learn.microsoft.com/entra/identity-platform/quickstart-register-app),
[Anmeldung bei IMAP, POP und SMTP](https://learn.microsoft.com/exchange/client-developer/legacy-protocols/how-to-authenticate-an-imap-pop-smtp-application-by-using-oauth),
[Servereinstellungen](https://support.microsoft.com/office/pop-imap-and-smtp-settings-8361e398-8af4-4e97-b147-6c6c4ac95353)

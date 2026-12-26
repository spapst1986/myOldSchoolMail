# Im Microsoft Store veröffentlichen

Aus dem Store installiert sich das Programm ohne die Warnung von Windows, und Updates kommen automatisch. Microsoft signiert das
Paket selbst; Konto und Veröffentlichung kosten nichts. Die Version auf GitHub läuft daneben unverändert weiter.

## Einmalig: Konto und Name

1. Auf <https://storedeveloper.microsoft.com> mit einem Microsoft-Konto anmelden und das Entwicklerkonto anlegen. Nur über diese
   Seite ist es kostenlos.
   - **Privatperson (Individual):** Ausweis und Selfie genügen. Gedacht für Programme, die nichts mit dem eigenen Geschäft zu tun haben.
   - **Firma (Company):** verlangt einen Nachweis, z. B. Gewerbeanmeldung oder D-U-N-S-Nummer, und eine E-Mail-Adresse der Firma.
   - Die Kontoart lässt sich später nicht ändern. Klingt der angezeigte Herausgeber nach einer Firma, verlangt Microsoft ein
     Firmenkonto ([Regel 10.14](https://learn.microsoft.com/windows/apps/publish/store-policies)). „MyArea.at“ könnte so verstanden werden.
2. Im [Partner Center](https://aka.ms/submitwindowsapp) unter „Apps und Spiele“ ein neues Produkt vom Typ **MSIX- oder PWA-App**
   anlegen und den Namen `myOldSchoolMail` reservieren.
3. Unter „Produktverwaltung“, „Produktidentität“ stehen drei Werte. Sie gehören buchstabengenau in `store/AppxManifest.xml`:

   | Partner Center | in AppxManifest.xml |
   |---|---|
   | Package/Identity/Name | `Identity`, `Name` |
   | Package/Identity/Publisher | `Identity`, `Publisher` |
   | Package/Properties/PublisherDisplayName | `PublisherDisplayName` |

   Die Werte sind nicht geheim, sie stehen in jedem veröffentlichten Paket.
4. Bei einem Anbieter wie GMX eine eigene E-Mail-Adresse nur für die Prüfer anlegen, IMAP dort freischalten und ein paar harmlose
   E-Mails hinschicken. Ohne Testzugang fällt ein E-Mail-Programm durch die Prüfung (Regel 10.3.1). Nie eine private Adresse verwenden.

## Jede Version

1. In `Directory.Build.props` die `<Version>` erhöhen. Der Store verlangt mindestens 1.0.0.
2. Auf GitHub unter „Actions“ den Ablauf „Paket für den Microsoft Store“ starten. Er baut das Paket, installiert es auf einem echten
   Windows, prüft es und legt es als `myOldSchoolMail-Store` ab. Das heruntergeladene ZIP entpacken.
3. Im Partner Center eine neue Übermittlung beginnen und die `.msix`-Datei unter „Pakete“ hochladen. Dass sie nicht signiert ist, passt so.
4. Nur beim ersten Mal ausfüllen:

   | Seite | Eintrag |
   |---|---|
   | Preise und Verfügbarkeit | kostenlos, alle Märkte. Beim ersten Mal die Sichtbarkeit auf „Private Zielgruppe“ stellen und nur sich selbst eintragen: So lässt sich das fertige Paket aus dem Store ausprobieren, bevor es alle sehen. |
   | Eigenschaften | Kategorie „Produktivität“; personenbezogene Daten: Ja |
   | Datenschutzrichtlinie | <https://github.com/spapst1986/myOldSchoolMail/blob/main/docs/datenschutz.md> |
   | Website, Support | <https://github.com/spapst1986/myOldSchoolMail>, dort auch `/issues` |
   | Altersfreigabe | Fragebogen wahrheitsgemäß: ein Programm zur Kommunikation, Benutzer können sich schreiben; kein Kauf, kein Glücksspiel um Geld, kein Standort |
   | Store-Eintrag Deutsch und Englisch | Texte aus [store/eintrag.md](../store/eintrag.md), Bilder je Sprache, Logo 300 x 300 |
   | Übermittlungsoptionen | Begründung für `runFullTrust` und Hinweise für die Prüfer, beides in [store/eintrag.md](../store/eintrag.md) |

5. „Zur Zertifizierung übermitteln“. Die Prüfung dauert meist einige Werktage.

## Was in der Store-Version anders ist

`StorePackage` erkennt beim Start, ob das Programm aus einem Paket läuft. Es ist dieselbe EXE.

- **Updates** macht der Store. Velopack ist aus, etwas anderes erlauben die Regeln nicht.
- **Daten** liegen in `%USERPROFILE%\myOldSchoolMail`. Unter `AppData` würde Windows sie beim Deinstallieren löschen. Die Ausnahme davon
  (`unvirtualizedResources`) ist laut Microsoft für solche Programme nicht vorgesehen.
- **Umstieg von GitHub:** Beim ersten Start kopiert das Programm die Daten der anderen Version. Danach haben beide ihre eigenen, deshalb
  die alte deinstallieren.
- **E-Mail-Programm:** Die Anmeldung für `mailto:` steht in `store/AppxManifest.xml`, nicht in der Registrierung.

`tools/store.ps1 <Ordner>` baut das Paket unter Windows auch auf dem eigenen Computer. Die Bilder im Paket kommen aus `tools/make-logo.py`.

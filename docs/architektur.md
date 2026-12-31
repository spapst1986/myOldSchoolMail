# Aufbau

| Projekt | Inhalt |
|---|---|
| `src/MyOldschoolMail.Core` | alles ohne Oberfläche: Datenbank, Abgleich, Senden, HTML-Aufbereitung, Sicherung, Texte |
| `src/MyOldschoolMail.App` | WPF-Oberfläche; ein Fenster, die Seiten liegen in `Views` |
| `tests/MyOldschoolMail.Tests` | Tests für Core, dazu Prüfungen auf fehlende Texte und Symbole |

## Schreibweise

Das Programm heißt `myOldSchoolMail`. Bis 0.10.0 war das „s“ klein. Projekte, EXE, Datenordner, Velopack-Kennung und die Einträge in der
Registrierung heißen absichtlich weiter `myOldschoolMail`, damit vorhandene Installationen, Updates und Daten weiter funktionieren.

## Daten

Alles liegt in einer SQLite-Datei: `%LOCALAPPDATA%\myOldschoolMail\mail.db`. E-Mails werden im Original gespeichert.
In der Version aus dem Microsoft Store ist es `%USERPROFILE%\myOldSchoolMail`, siehe [store.md](store.md).
Das Passwort ist mit dem Windows-Benutzerkonto verschlüsselt (DPAPI); auf einem anderen PC ist es neu einzugeben.
Die E-Mails selbst sind weder in der Datenbank noch in der Sicherung verschlüsselt.

## Abgleich

- Jede Änderung (gelesen, verschoben, gelöscht) gilt sofort lokal und kommt in die Tabelle `pending`. Der nächste Abgleich
  überträgt sie. „Rückgängig“ vor dem Abgleich streicht den Eintrag einfach wieder.
- IMAP: E-Mails ohne Server-Kennung (gesendet, verschoben) werden über die Message-ID zugeordnet, damit nichts doppelt erscheint.
  Was am Server fehlt, wird auch lokal entfernt.
- Eigene Ordner stehen in der Tabelle `folders`. Ihre Nummern beginnen bei 100 und gelten überall als `MailFolderKind`, deshalb
  brauchen Verschieben, Löschen und Abgleich keine Sonderfälle. `folders.state` hält den letzten Stand des Servers (Anzahl,
  nächste Kennung, ungelesen); stimmt er noch, wird der Ordner übersprungen. Wer lokal etwas ändert, das der Server nie
  erfährt, muss `state` leeren. Verschwindet ein Ordner auf dem Server, verschwindet er auch hier.
- Entwürfe liegen bei IMAP auch auf dem Server. Jedes Speichern ist dort eine neue E-Mail, die alte wird gelöscht.
- Gmail archiviert, was man außerhalb des Papierkorbs löscht. Endgültiges Löschen geht dort deshalb über den Papierkorb.
- POP: `pop_seen` merkt sich Abgeholtes. Der Papierkorb ist nur lokal; endgültiges Löschen wirkt auch auf dem Server.
- Nach einer Wiederherstellung steht `keep_local` auf 1. Sonst würde der nächste Abgleich gerade die E-Mails wieder
  entfernen, die man zurückholen wollte.

## Schutz

- HTML-E-Mails: `HtmlView` entfernt Skripte und Formulare, eine Content-Security-Policy sperrt den Rest, WebView2 läuft ohne JavaScript.
  Bilder aus dem Internet lädt erst ein Klick. Ohne WebView2 erscheint die E-Mail als Text.
- Drucken geht über das eigene `PrintWindow` mit Seitenansicht und Druckerwahl, denn das Druckfenster von Windows 11 zeigt für
  Win32-Programme keine Vorschau. Text und Sudoku (`DocumentPrintJob`) erscheinen als Bilder, HTML-E-Mails (`WebPrintJob`) als
  PDF-Datei in einem zweiten WebView2. Gedruckt wird immer das Original. Unter Wine geht das Drucken selbst nicht.
- Als E-Mail-Programm meldet sich `DefaultMailApp` nur für den angemeldeten Benutzer an (beim Installieren, Aktualisieren und über
  den Knopf in den Einstellungen); beim Entfernen verschwindet der Eintrag. Zum Standard machen kann es nur der Benutzer selbst in den
  Windows-Einstellungen. Einen angeklickten Link liest `MailtoLink`. Läuft das Programm schon, legt der zweite Start ihn als Datei
  `*.mailto` in den Datenordner und weckt das offene Fenster. Anhänge und Blindkopien aus Links werden nie übernommen.
- Die Unterschrift (Einstellung `signature`) setzt `MailComposer` beim Anlegen ein. Ein geöffneter Entwurf bekommt sie nicht noch einmal.
- Links öffnen erst nach einer Rückfrage mit dem wirklichen Ziel, mit Warnung, wenn der sichtbare Text eine andere Adresse nennt.
- Gefährliche Dateiarten lassen sich nicht öffnen, alle anderen Anhänge bekommen die Windows-Kennzeichnung „aus dem Internet“.

## Schreiben mit Format und Bildern

- `RichText` (Core) kennt nur, was der Editor anbietet: fett, kursiv, unterstrichen, vier Größen, vier Farben, Aufzählung, Bilder. Es
  schreibt und liest das HTML; fremde Entwürfe und Text aus Word werden darauf vereinfacht. Neue Formate gehören zuerst dorthin.
- Ohne Format geht weiter eine reine Text-E-Mail hinaus (`Draft.Rich` ist dann null), sonst Text und HTML zusammen. Bilder hängen als
  eingebettete Teile (`cid:`) daran.
- `MailEditor` ist ein `RichTextBox`, der Einfügen selbst übernimmt und Tastenkürzel für nicht unterstützte Formate sperrt. Bilder zeigt er
  über einen Ressourcen-Verweis und eine Kennung im `Tag`, sonst wären sie nach „Rückgängig“ weg.
- `Pictures` verkleinert auf 1600 Bildpunkte und dreht Handyfotos nach `JpegOrientation`. Ein Anhang bleibt dagegen immer das Original.
- Antworten und Weiterleiten zitieren weiterhin nur Text; Bilder der ursprünglichen E-Mail kommen beim Weiterleiten als Anhang mit.
- Unter Wine fehlen die Aufzählungspunkte im Schreibfeld, weil WPF sie mit der Windows-Schrift „Wingdings“ zeichnet.

## Spam und falsche Absender

- Tabelle `senders`: gesperrte und ausdrücklich bekannte Adressen. E-Mails gesperrter Absender verschiebt der Abgleich gleich
  nach dem Laden in den Spam-Ordner, bei IMAP auch auf dem Server. Gelöscht wird nichts.
- `SenderCheck` prüft beim Öffnen und nur auf dem Computer: bekannter Firmenname mit fremder oder nachgeahmter Adresse, Behörde
  oder Bank mit kostenloser Adresse, andere Adresse im Namen, Name aus dem Adressbuch mit neuer Adresse, und das
  DMARC-Ergebnis des eigenen Anbieters. „Ich kenne diese Adresse“ schaltet alles außer dem DMARC-Ergebnis ab.
- Tabelle `safe_domains`: eigene Banken und andere sichere Absender als Domain, Unterdomains gelten mit (`SafeDomain`). Sobald eine Bank
  eingetragen ist, warnt `SenderCheck` auch bei echten Adressen aller anderen bekannten Banken. Es warnt nur und verschiebt nichts.
- Grün („Ihre Bank“) verlangt zusätzlich ein DMARC-„pass“ des eigenen Anbieters, denn eine Absenderadresse lässt sich fälschen. Wessen Zeile
  zählt, steht in `SenderCheck.ConfirmedBy`: bisher Gmail, Yahoo und Microsoft. Weitere Anbieter erst aufnehmen, wenn an echten E-Mails
  geprüft ist, wie sie sich nennen und dass sie die Zeile immer schreiben; sonst könnte sich ein Betrüger selbst bestätigen.
- Die Liste der Firmen steht in `SenderCheck.Brands`, `IsBank` kennzeichnet Banken. PayPal und Karten zählen bewusst nicht dazu. Fehlt dort eine echte Domain, warnt das Programm zu Unrecht; deutsche
  Sparkassen und Volksbanken haben z. B. je eine eigene.

## Serverdaten

`Providers` kennt GMX, WEB.DE, A1, T-Online, Gmail, iCloud, Yahoo und Microsoft. Für andere Adressen wird der Teil nach dem @ bei der
Mozilla-Datenbank `autoconfig.thunderbird.net` abgefragt, danach werden übliche Servernamen versucht.

## Microsoft-Konten

`MicrosoftSignIn` meldet über den Browser an (OAuth 2.0 mit PKCE, Rückweg über `http://localhost`). Statt des Passworts liegt
der Schlüssel (Refresh Token) DPAPI-verschlüsselt in der Datenbank. `AppState.SecretForAsync` holt damit den etwa eine Stunde
gültigen Zugang. Einrichtung: [microsoft-anmeldung.md](microsoft-anmeldung.md).

Outlook.com legt Gesendetes selbst ab und kann die Message-ID dabei ändern. Deshalb lädt das Programm dort keine Kopie hoch
und ordnet notfalls über Betreff und Zeit zu.

Gmail, iCloud und Yahoo nutzen bewusst App-Passwörter: Eine Browser-Anmeldung bei Google verlangt eine Prüfung der App durch Google.

## Sprache

`Texts` liest Deutsch aus `Texte.resx` und Englisch aus `Texte.en.resx`. Ohne eigene Wahl gilt die Sprache von Windows. Ein
Wechsel in den Einstellungen startet das Programm neu, weil `{l:T …}` nur einmal beim Aufbau einer Seite gelesen wird.
Datumsangaben immer über `Texts.Date`.

## Updates

`Updater` sucht beim Start mit Velopack bei den GitHub-Releases nach einer neuen Version. Geladen und eingespielt wird erst nach
„Jetzt aktualisieren“; ohne Internet oder ohne Installation geschieht nichts. Die Velopack-Kennung `MyArea.MyOldschoolMail`
muss anders heißen als der Datenordner `myOldschoolMail`, weil das Deinstallieren `%LOCALAPPDATA%\<Kennung>` löscht.
Veröffentlichen und ausprobieren: [veroeffentlichen.md](veroeffentlichen.md). In der Version aus dem Microsoft Store ist das alles aus: [store.md](store.md).

## Sudoku

- `SudokuGenerator` leert ein volles Feld, solange es genau eine Lösung gibt. `SudokuLogic` löst danach ohne Raten; der schwerste
  nötige Schritt bestimmt die Stufe. Dieselben Schritte liefern die Erklärungen der Tipps.
- Punkte: 100 minus angezeigte Fehler. Dieselbe falsche Zahl im selben Feld zählt einmal, Tipps kosten nichts.
- Das laufende Spiel liegt nach jedem Zug in den Einstellungen (`sudokugame`), gelöste Spiele in der Tabelle `sudoku`.

## Schnapsen

- `SchnapsenHand` kennt nur das Ausspielen, `SchnapsenGame` Geben, Ansagen, Hausregeln und Punkte bis zum Bummerl. Gespeichert werden
  Startzahl und Züge; beim Laden wird nachgespielt. **Änderungen an Regeln oder Geben machen angefangene Partien ungültig**, sie
  werden dann verworfen.
- `SchnapsenAi` bekommt zwar das ganze Blatt, verteilt aber vor dem Rechnen alles neu, was der Spieler nicht wissen kann. Ein Test
  prüft, dass andere verdeckte Karten den Zug nicht ändern. Die Stufen unterscheiden sich in der Zahl gedachter Verteilungen und
  darin, wie oft er unaufmerksam spielt.
- Fertige Stiche stehen in `SchnapsenHand.Won`. Für jede Ansage liegt im Stapel des Ansagers eine Karte offen (`Open`), aber erst,
  wenn er einen Stich hat; die zweite Karte des Paares bleibt verdeckt in der Hand. Beides dient nur der Anzeige, der Computer
  merkt sich ohnehin alle gespielten Karten. Während man Stiche ansieht, wartet das Spiel.
- Regeln nach pagat.com und Piatnik; was je Gegend verschieden ist, steht auf der Seite „Einrichten“ (`SchnapsenRules`).
- Die Kartenbilder sind eigene Zeichnungen aus `tools/make-cards.py`, das `Cards.xaml` erzeugt. `CardFace` setzt die Karten zusammen.
  Vom überlieferten doppeldeutschen Blatt stammen nur die Themen (Wilhelm Tell, Jahreszeiten). Bilder käuflicher Karten gehören
  weder ins Programm noch ins Repo, auch nicht als Vorlage.
- Eigene Bilder des Benutzers für Karten und Farbzeichen (`CardPictures`) liegen verkleinert in den Einstellungen und damit in der
  Sicherung, ebenso seine Namen für die vier Farben, je Blatt getrennt. Die Namen der Mitspieler stehen in `SchnapsenOptions`.
- Den Tisch baut `SchnapsenView.Table.cs` nach jedem Zug neu auf. Damit Karten wandern, merkt es sich den Platz jeder offenen Karte und
  lässt sie vom alten an den neuen fliegen (`Place`, `Motion`). Die Elemente stehen dabei schon am Ziel, deshalb darf jederzeit neu
  aufgebaut werden. Bewegungen entfallen, wenn sie hier oder in Windows ausgeschaltet sind.
- Zu zweit hat `SchnapsenHand` nach dem Stich schon nachgezogen. Bis man selbst abhebt, blendet die Anzeige diese Karten nur aus (`_undrawn`).
- Die Bilder der Mitspieler zeichnet ebenfalls `tools/make-cards.py` (`AVATARS`), eigene liegen wie die Kartenbilder in den Einstellungen
  (`PlayerPictures`). Die Tischflächen rechnet `tools/make-tables.py`; auf hellen Tischen gehört dunkle Schrift (`TableStyle.Ink`).

## Mahjong

- Das Spiel für eine Person: gleiche, freie Steine paarweise abräumen. `MahjongLayout` hält je Stufe vier Legemuster in halben Steinbreiten,
  `MahjongGame` das laufende Spiel. Ein neues Muster ist dort eine Zeichnung aus Ziffern
  (Höhe je Platz); die Tests prüfen Zahl und Lösbarkeit. Die Muster sind selbst entworfen. **Wer ein Muster oder die Reihenfolge in `MahjongPattern` ändert, macht angefangene Spiele ungültig**, sie werden dann verworfen.
- Jedes Spiel geht auf: Verteilt wird, indem der volle Aufbau paarweise geleert wird und jedes Paar dabei dasselbe Bild bekommt. Dieser
  Weg (`_plan`) wird bei jedem Zug angepasst und liefert die Tipps. Passt er nicht mehr, sucht `FindPlan` durch Probieren einen neuen.
- „Mischen“ verteilt nur die übrigen Steine neu, ebenfalls lösbar. Geht das an den alten Plätzen nicht (zwei Steine übereinander),
  kommen sie auf die unterste Ebene.
- Anders als im klassischen Satz gibt es jedes Bild genau viermal. Blumen und Jahreszeiten, von denen sonst verschiedene zusammenpassen,
  sind durch Blume und Schmetterling ersetzt, damit ohne Ausnahme gilt: Nur gleiche Bilder gehören zusammen.
- Die Bilder erzeugt `tools/make-mahjong.py` als `Mahjong.xaml`.

## Fehler melden

`BugReport` öffnet ein vorausgefülltes GitHub-Formular im Browser. Ein direkter Versand bräuchte einen Zugangsschlüssel in der
EXE, den jeder auslesen könnte. Aus demselben Grund kommt das Bildschirmfoto über die Zwischenablage. E-Mail-Adressen und der
Windows-Benutzername werden aus den technischen Angaben entfernt, und der Benutzer sieht alles vorher.

## Logo

`assets/logo.svg`, für kleine Größen `assets/logo-klein.svg`. `tools/make-logo.py` erzeugt daraus PNG und `app.ico`.

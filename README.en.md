<img src="assets/logo.png" width="120" alt="">

# myOldSchoolMail

[Deutsch](README.md)

A simple email program for Windows, made for people over 60: large text, large symbols, few functions, plain words.

- IMAP and POP accounts, encrypted connections only (SSL/TLS or STARTTLS)
- Inbox, sent, drafts, spam, trash, your own folders (IMAP), address book, search, attachments, signature, printing with preview, can be your default e-mail program in Windows
- Format your text while writing (bold, italic, size, colour, list) and place pictures right in it
- Mark as spam, block senders, and warnings about false senders such as someone posing as a bank
- Before a link opens, it shows where the link goes and advises against signing in to a bank through an email
- Enter your own banks: the program then warns about emails from all other known banks
- A calendar that only appears once it is switched on, without reminders
- Backup to a folder of your choice, for example a USB stick, and restore
- Games that only appear once switched on: Sudoku in four levels with hints, points and statistics, and the
  Austrian card game Schnapsen for two, three or four players with adjustable house rules, tables and player pictures,
  and Mahjong solitaire (clearing matching tiles in pairs) with 72, 108 or 144 tiles and four patterns each
- Shows at startup when there is a new version, and updates at the click of a button
- Three text sizes, German and English

Published by [MyArea.at](https://www.myarea.at). The program is free and was created using artificial intelligence (Claude by Anthropic).

## Installation

Download the installer `MyArea.MyOldschoolMail-win-Setup.exe` (Windows 10 or 11, 64-bit) from the
[releases](https://github.com/spapst1986/myOldSchoolMail/releases) and start it. It needs no administrator rights. The file is
not signed yet, so Windows asks: choose "More info", then "Run anyway". Uninstalling keeps your emails.

Gmail, iCloud and Yahoo need an app password; the program explains the steps. Outlook, Hotmail and Live sign in through the
browser, which still needs a one-time registration with Microsoft ([instructions in German](docs/microsoft-anmeldung.md)).

## Reporting problems

Use "Report problem" at the bottom left of the program, or [Issues](https://github.com/spapst1986/myOldSchoolMail/issues).
Reports are public: please do not include passwords or private emails.

## Development

.NET 10 SDK. Code comments and developer documentation are in German.

```
dotnet build MyOldschoolMail.slnx
dotnet test MyOldschoolMail.slnx
tools/release.sh publish
```

## Licence and liability

[MIT License](LICENSE), © 2026 MyArea.at. Licences of the components used: [THIRD-PARTY-NOTICES.txt](THIRD-PARTY-NOTICES.txt).
[Privacy policy](docs/datenschutz.md#privacy-policy-for-myoldschoolmail). The program is offered without warranty. As far as the law allows, the publisher is not liable for damage caused by its use.
The warnings about false senders do not detect every fraud.

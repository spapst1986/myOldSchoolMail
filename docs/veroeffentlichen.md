# Neue Version veröffentlichen

1. In `Directory.Build.props` die `<Version>` erhöhen, z. B. von 0.5.0 auf 0.5.1, und nach `main` übernehmen.
2. Auf GitHub unter „Actions“ den Ablauf „Neue Version veröffentlichen“ wählen, „Run workflow“. Er testet, baut das
   Installationsprogramm und legt unter „Releases“ einen Entwurf an.
3. Entwurf öffnen, kurz beschreiben, was neu ist, und „Publish release“ drücken. Erst jetzt sehen ihn die Benutzer:
   Beim nächsten Start zeigt das Programm „Eine neue Version ist da“.

Das Programm fragt ohne Anmeldung bei GitHub nach. Solange das Repo privat ist, findet es deshalb keine Updates.
Vorabversionen („pre-release“) werden nicht angeboten.

## Vorher auf dem eigenen Computer ausprobieren

`tools/release.sh publish` baut alles in den Ordner `publish` (unter Windows in der Git Bash). Mit einer zweiten, höheren Version
im selben Ordner lässt sich auch das Aktualisieren testen: Installationsprogramm der ersten Version ausführen, dann die
Umgebungsvariable `MOSM_UPDATES` auf den Ordner setzen und das Programm starten.

## Signieren

Das Installationsprogramm ist nicht signiert, deshalb warnt Windows beim Herunterladen. Ein Zertifikat kostet Geld; `vpk pack`
kann damit umgehen, sobald eines da ist: <https://docs.velopack.io/packaging/signing>. Im Microsoft Store gibt es diese Warnung nicht:
[store.md](store.md).

#!/usr/bin/env bash
# Baut das Installationsprogramm und die Update-Dateien mit Velopack, unter Windows, Linux oder macOS.
# Aufruf: tools/release.sh <Zielordner>   Version: Directory.Build.props
# Liegen im Zielordner schon Dateien der vorigen Version, entsteht zusätzlich ein kleines Update-Paket.
# Unter Linux braucht es dafür das Programm zstd (apt install zstd).
set -euo pipefail
target=$(mkdir -p "$1" && cd "$1" && pwd)
cd "$(dirname "$0")/.."

# Nie auf „myOldschoolMail“ ändern: Velopack installiert nach %LOCALAPPDATA%\<Kennung> und löscht diesen Ordner beim
# Entfernen. Unter %LOCALAPPDATA%\myOldschoolMail liegen die E-Mails.
id=MyArea.MyOldschoolMail
version=$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' Directory.Build.props)
publish=$(mktemp -d)
trap 'rm -rf "$publish"' EXIT

dotnet publish src/MyOldschoolMail.App --configuration Release --runtime win-x64 --output "$publish"
dotnet tool restore
dotnet vpk '[win]' pack --packId "$id" --packVersion "$version" --packDir "$publish" --mainExe myOldschoolMail.exe \
  --packTitle myOldschoolMail --packAuthors MyArea.at --icon src/MyOldschoolMail.App/app.ico --runtime win-x64 --outputDir "$target"

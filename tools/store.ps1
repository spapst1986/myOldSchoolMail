# Baut das Paket für den Microsoft Store. Läuft nur unter Windows und braucht das Windows SDK (kommt mit Visual Studio).
# Aufruf: pwsh tools/store.ps1 <Zielordner>   Version: Directory.Build.props
# Das Paket ist nicht signiert, das übernimmt Microsoft nach der Prüfung. Installieren lässt es sich so nicht.
param([Parameter(Mandatory)][string]$Target)
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true

$target = (New-Item -ItemType Directory -Force $Target).FullName
$root = Split-Path $PSScriptRoot
$version = [version]([xml](Get-Content "$root/Directory.Build.props")).Project.PropertyGroup.Version
if ($version.Major -eq 0) { throw 'Der Store verlangt eine Version ab 1.0.0.' }

$sdk = Get-ChildItem "${env:ProgramFiles(x86)}/Windows Kits/10/bin/10.*/x64/makeappx.exe" |
    Sort-Object { [version]$_.Directory.Parent.Name } | Select-Object -Last 1 -ExpandProperty DirectoryName
if (!$sdk) { throw 'Das Windows SDK fehlt.' }

$layout = Join-Path ([IO.Path]::GetTempPath()) "mosm-store-$PID"
try {
    # Zuerst nur Beschreibung und Bilder, damit das Verzeichnis der Bilder (resources.pri) nicht auch Programmdateien enthält.
    New-Item -ItemType Directory $layout | Out-Null
    Copy-Item "$root/store/Bilder" $layout -Recurse
    [xml]$manifest = Get-Content "$root/store/AppxManifest.xml"
    # Die vierte Stelle gehört dem Store und muss 0 sein.
    $manifest.Package.Identity.Version = "$($version.ToString(3)).0"
    $manifest.Save("$layout/AppxManifest.xml")
    & "$sdk/makepri.exe" createconfig /cf "$layout.xml" /dq de /pv 10.0.0 /o
    # Ohne diesen Teil entstünden eigene Verzeichnisse je Bildgröße, die nur in mehrteiligen Paketen gelten.
    [xml]$config = Get-Content "$layout.xml"
    $config.resources.RemoveChild($config.resources.SelectSingleNode('packaging')) | Out-Null
    $config.Save("$layout.xml")
    & "$sdk/makepri.exe" new /pr $layout /cf "$layout.xml" /mn "$layout/AppxManifest.xml" /of "$layout/resources.pri" /o

    dotnet publish "$root/src/MyOldschoolMail.App" --configuration Release --runtime win-x64 --output $layout
    $package = Join-Path $target "myOldSchoolMail-$($version.ToString(3))-Store.msix"
    & "$sdk/makeappx.exe" pack /d $layout /p $package /o | Where-Object { $_ -notlike 'Processing*' -and $_ }
}
finally {
    Remove-Item $layout, "$layout.xml" -Recurse -Force -ErrorAction Ignore
}
if ($manifest.Package.Identity.Publisher -eq 'CN=Platzhalter') {
    Write-Warning 'store/AppxManifest.xml enthält noch Platzhalter. Dieses Paket nimmt der Store nicht an.'
}
$package

# Installiert das Store-Paket auf diesem Computer, prüft das Wichtigste und entfernt es wieder. Gedacht für GitHub Actions:
# Es braucht Administratorrechte, vertraut kurz einem selbst erstellten Zertifikat und startet mit leeren Daten.
# Aufruf: pwsh tools/store-test.ps1 <Paket> <Ordner für Bilder>
param([Parameter(Mandatory)][string]$Package, [Parameter(Mandatory)][string]$Output)
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
Add-Type -AssemblyName System.Windows.Forms, System.Drawing, System.IO.Compression.FileSystem

$data = Join-Path $env:USERPROFILE 'myOldSchoolMail'
$old = Join-Path $env:LOCALAPPDATA 'myOldschoolMail'
if ((Test-Path $data) -or (Test-Path $old)) { throw 'Auf diesem Computer gibt es schon Daten von myOldSchoolMail.' }
$output = (New-Item -ItemType Directory -Force $Output).FullName

function Check([string]$what, [bool]$ok) {
    if (!$ok) {
        Save-Screen 'fehler'
        Get-Content "$data/fehler.log" -ErrorAction Ignore | Write-Host
        throw "Nicht in Ordnung: $what"
    }
    Write-Host "OK: $what"
}

function Wait-For([scriptblock]$condition) {
    foreach ($i in 1..60) { if (& $condition) { return $true }; Start-Sleep -Milliseconds 500 }
    $false
}

function Save-Screen([string]$name) {
    $area = [Windows.Forms.Screen]::PrimaryScreen.Bounds
    $image = [Drawing.Bitmap]::new($area.Width, $area.Height)
    [Drawing.Graphics]::FromImage($image).CopyFromScreen($area.Location, [Drawing.Point]::Empty, $area.Size)
    $image.Save((Join-Path $output "$name.png"))
}

function Get-App { Get-Process myOldschoolMail -ErrorAction Ignore | Where-Object MainWindowHandle }

function Stop-App {
    # Gleich nach dem Start nimmt das Fenster das Schließen noch nicht an, deshalb mehrmals.
    Check 'Programm lässt sich schließen' (Wait-For {
        Get-App | ForEach-Object { $_.CloseMainWindow() | Out-Null }
        !(Get-Process myOldschoolMail -ErrorAction Ignore)
    })
}

$zip = [IO.Compression.ZipFile]::OpenRead((Resolve-Path $Package))
[xml]$manifest = [IO.StreamReader]::new($zip.GetEntry('AppxManifest.xml').Open()).ReadToEnd()
$zip.Dispose()

# Signierte Kopie, denn das Original bleibt für den Store ohne Signatur.
$signed = Join-Path ([IO.Path]::GetTempPath()) 'mosm-test.msix'
Copy-Item $Package $signed -Force
$certificate = New-SelfSignedCertificate -Type CodeSigningCert -Subject $manifest.Package.Identity.Publisher -CertStoreLocation Cert:\CurrentUser\My
$file = Join-Path ([IO.Path]::GetTempPath()) 'mosm-test.cer'
Export-Certificate -Cert $certificate -FilePath $file | Out-Null
$trusted = Import-Certificate $file -CertStoreLocation Cert:\LocalMachine\TrustedPeople
$signtool = Get-ChildItem "${env:ProgramFiles(x86)}/Windows Kits/10/bin/10.*/x64/signtool.exe" | Select-Object -Last 1
try {
    & $signtool sign /fd SHA256 /sha1 $certificate.Thumbprint $signed
    Add-AppxPackage $signed
    $installed = Get-AppxPackage $manifest.Package.Identity.Name
    Check 'Paket ist installiert' ($null -ne $installed)
    $id = "$($installed.PackageFamilyName)!App"

    Start-Process "shell:AppsFolder\$id"
    Check 'Programm startet' (Wait-For { Get-App })
    Start-Sleep 5
    Save-Screen 'erster-start'
    Check 'Daten liegen im Benutzerordner' (Test-Path "$data/mail.db")
    Check 'nichts liegt unter AppData' (!(Test-Path $old) -and !(Test-Path "$env:LOCALAPPDATA/Packages/$($installed.PackageFamilyName)/LocalCache/Local/myOldschoolMail"))
    Check 'nichts in der Registrierung eingetragen' (!(Test-Path HKCU:\Software\MyArea.at))
    Check 'kein Fehler im Protokoll' (!(Test-Path "$data/fehler.log"))
    Stop-App

    # Umstieg von der Version aus GitHub: Deren Daten liegen unter AppData und werden kopiert.
    Move-Item $data $old
    $before = (Get-FileHash "$old/mail.db").Hash
    Start-Process "shell:AppsFolder\$id"
    Check 'Programm startet mit alten Daten' (Wait-For { Get-App })
    Check 'alte Daten sind übernommen' (Wait-For { Test-Path "$data/mail.db" })
    Check 'alte Daten sind unverändert' ((Get-FileHash "$old/mail.db").Hash -eq $before)
    Check 'kein Fehler im Protokoll' (!(Test-Path "$data/fehler.log"))
    Stop-App

    Remove-AppxPackage $installed.PackageFullName
    Check 'nach dem Deinstallieren sind die Daten noch da' (Test-Path "$data/mail.db")
}
finally {
    Get-AppxPackage $manifest.Package.Identity.Name | Remove-AppxPackage
    Remove-Item $data, $old, $signed, $file -Recurse -Force -ErrorAction Ignore
    Remove-Item "Cert:\LocalMachine\TrustedPeople\$($trusted.Thumbprint)", "Cert:\CurrentUser\My\$($certificate.Thumbprint)" -ErrorAction Ignore
}

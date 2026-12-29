# Crée dist\RMXP-Plus-Setup-<version>.exe. Nécessite le SDK .NET et NSIS 3 (https://nsis.sourceforge.io).
param([ValidatePattern('^\d+\.\d+\.\d+$')][string]$Version)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
# Sans -Version : celle du projet.
if (-not $Version) { $Version = ([xml](Get-Content "$root\src\RPGMakerXP.Modern.App\RPGMakerXP.Modern.App.csproj" -Raw)).Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1 }
$nsis = "${env:ProgramFiles(x86)}\NSIS\makensis.exe"
if (-not (Test-Path $nsis)) { throw "NSIS est introuvable : $nsis" }

# Tout se fait dans un dossier temporaire : l'éditeur peut rester ouvert.
$work = Join-Path ([IO.Path]::GetTempPath()) "rmxp-plus-setup-$PID"
$app = Join-Path $work 'app'
try {
    # Version autonome : .NET est inclus, rien d'autre à installer.
    dotnet publish "$root\src\RPGMakerXP.Modern.App" -c Release -r win-x64 --self-contained true --artifacts-path "$work\build" -o $app `
        -p:Version=$Version -p:DebugType=none -p:SatelliteResourceLanguages=fr -nologo -v quiet
    if ($LASTEXITCODE) { throw 'La publication a échoué.' }

    # Liste exacte des fichiers à retirer lors de la désinstallation.
    $list = @(Get-ChildItem $app -Recurse -File | ForEach-Object { 'Delete "$INSTDIR\' + $_.FullName.Substring($app.Length + 1) + '"' })
    $list += @(Get-ChildItem $app -Recurse -Directory | Sort-Object { $_.FullName.Length } -Descending | ForEach-Object { 'RMDir "$INSTDIR\' + $_.FullName.Substring($app.Length + 1) + '"' })
    [IO.File]::WriteAllLines("$work\fichiers.nsh", $list, [Text.UTF8Encoding]::new($true))

    New-Item -ItemType Directory -Force "$root\dist" | Out-Null
    $output = "$root\dist\RMXP-Plus-Setup-$Version.exe"
    & $nsis /V2 /WX "/DVERSION=$Version" "/DSOURCE=$app" "/DUNLIST=$work\fichiers.nsh" "/DOUTPUT=$output" "$PSScriptRoot\setup.nsi"
    if ($LASTEXITCODE) { throw "La création de l'installateur a échoué." }
    '{0} ({1:N0} Mo)' -f $output, ((Get-Item $output).Length / 1MB)
}
finally { if (Test-Path $work) { Remove-Item $work -Recurse -Force } }

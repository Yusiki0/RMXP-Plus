# Builds dist\RMXP-Plus-Setup-<version>.exe. Requires the .NET SDK and NSIS 3 (https://nsis.sourceforge.io).
param([ValidatePattern('^\d+\.\d+\.\d+$')][string]$Version)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
# Without -Version, use the one from the project file.
if (-not $Version) { $Version = ([xml](Get-Content "$root\src\RmxpPlus.App\RmxpPlus.App.csproj" -Raw)).Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1 }
$nsis = "${env:ProgramFiles(x86)}\NSIS\makensis.exe"
if (-not (Test-Path $nsis)) { throw "NSIS not found: $nsis" }

# Everything happens in a temporary folder, so the editor may stay open.
$work = Join-Path ([IO.Path]::GetTempPath()) "rmxp-plus-setup-$PID"
$app = Join-Path $work 'app'
try {
    # Self-contained build: .NET is included, nothing else to install.
    dotnet publish "$root\src\RmxpPlus.App" -c Release -r win-x64 --self-contained true --artifacts-path "$work\build" -o $app `
        -p:Version=$Version -p:DebugType=none -p:SatelliteResourceLanguages=fr -nologo -v quiet
    if ($LASTEXITCODE) { throw 'Publishing failed.' }

    # Exact list of files to remove when uninstalling.
    $list = @(Get-ChildItem $app -Recurse -File | ForEach-Object { 'Delete "$INSTDIR\' + $_.FullName.Substring($app.Length + 1) + '"' })
    $list += @(Get-ChildItem $app -Recurse -Directory | Sort-Object { $_.FullName.Length } -Descending | ForEach-Object { 'RMDir "$INSTDIR\' + $_.FullName.Substring($app.Length + 1) + '"' })
    [IO.File]::WriteAllLines("$work\files.nsh", $list, [Text.UTF8Encoding]::new($true))

    New-Item -ItemType Directory -Force "$root\dist" | Out-Null
    $output = "$root\dist\RMXP-Plus-Setup-$Version.exe"
    & $nsis /V2 /WX "/DVERSION=$Version" "/DSOURCE=$app" "/DUNLIST=$work\files.nsh" "/DOUTPUT=$output" "$PSScriptRoot\setup.nsi"
    if ($LASTEXITCODE) { throw 'Building the installer failed.' }
    '{0} ({1:N0} MB)' -f $output, ((Get-Item $output).Length / 1MB)
}
finally { if (Test-Path $work) { Remove-Item $work -Recurse -Force } }

# .\deploy.ps1            test and build; copies nothing
# .\deploy.ps1 -Install   the same, then copy into the game, its server and the headless client
# .\deploy.ps1 -Remove    remove the mod from all of them
param([switch]$Install, [switch]$Remove, [string]$GamePath = 'F:\SPT-5.0', [string]$HeadlessPath = 'F:\SPT-FIKA-headless')
$ErrorActionPreference = 'Stop'
$target = Join-Path $GamePath 'SPT_Runtime\user\mods\Outrider3dReplay'
$clients = @($GamePath, $HeadlessPath | Where-Object { Test-Path -LiteralPath $_ } | ForEach-Object { Join-Path $_ 'BepInEx\plugins\Outrider3dReplay' })
$output = Join-Path $PSScriptRoot 'src\RaidReplay.Server\bin\Release\net10.0'
if (($Install -or $Remove) -and (Get-Process -Name 'SPT.Server', 'EscapeFromTarkov' -ErrorAction SilentlyContinue)) { throw 'The game or SPT.Server is running. Close them first.' }
if ($Remove) {
    foreach ($folder in @($target) + $clients) { if (Test-Path -LiteralPath $folder) { Remove-Item -LiteralPath $folder -Recurse -Force; Write-Host "Removed $folder" } }
    return
}
dotnet test (Join-Path $PSScriptRoot 'src\RaidReplay.Tests') -c Release --nologo -v q
if ($LASTEXITCODE -ne 0) { throw 'A test failed.' }
dotnet build (Join-Path $PSScriptRoot 'src\RaidReplay.Server') -c Release --nologo -v q "-p:SptPath=$GamePath"
if ($LASTEXITCODE -ne 0) { throw 'The build failed.' }
dotnet build (Join-Path $PSScriptRoot 'src\RaidReplay.Plugin') -c Release --nologo -v q "-p:SptPath=$GamePath"
if ($LASTEXITCODE -ne 0) { throw 'The build of the client part failed.' }
if (-not $Install) { Write-Host 'All checks passed. Nothing was copied. Use -Install to copy.'; return }
New-Item -ItemType Directory -Force -Path $target | Out-Null
Copy-Item (Join-Path $output 'RaidReplay.Server.dll'), (Join-Path $output 'RaidReplay.Core.dll') $target -Force
if (-not (Test-Path (Join-Path $target 'config.json'))) { Copy-Item (Join-Path $output 'config.json') $target }
# Sheets of older versions must not stay.
foreach ($old in 'maps', 'maps-paper') { if (Test-Path (Join-Path $target $old)) { Remove-Item -LiteralPath (Join-Path $target $old) -Recurse -Force } }
Copy-Item (Join-Path $PSScriptRoot 'maps') $target -Recurse -Force
foreach ($client in $clients) {
    New-Item -ItemType Directory -Force -Path $client | Out-Null
    Copy-Item (Join-Path $PSScriptRoot 'src\RaidReplay.Plugin\bin\Release\net10.0\Outrider3dReplay.dll') $client -Force
}
Write-Host "Installed to $target and $($clients -join ', ')"

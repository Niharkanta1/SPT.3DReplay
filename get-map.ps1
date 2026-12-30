# Draws a map with PaperMaps and puts it, with its 3D model, into the folder "maps". Example: .\get-map.ps1 interchange
param([Parameter(Mandatory)][ValidatePattern('^[a-z0-9_]+$')][string]$Map)
$ErrorActionPreference = 'Stop'
$paper = Join-Path $PSScriptRoot '..\PaperMaps'
Push-Location $paper
try {
    dotnet build tool -c Release -v q --nologo | Out-Null
    if ($LASTEXITCODE -ne 0) { throw 'PaperMaps could not be built.' }
    $tool = '.\tool\bin\Release\net10.0-windows\PaperMaps.exe'
    $photos = Get-Content "photos\$Map\map.json" -Raw | ConvertFrom-Json
    if (-not $photos.wallCell) { throw "photos\$Map was made before Outrider 0.31.1 and has no walls. Press Ctrl+F11 on this map again." }
    & $tool $Map straighten
    & $tool $Map 3000 plain
    foreach ($image in $photos.images | Where-Object { $_.walls }) { & $tool $Map 3000 plain ([IO.Path]::GetFileNameWithoutExtension($image.file)) }
    & $tool $Map scan
    $to = Join-Path $PSScriptRoot "maps\$Map"
    New-Item -ItemType Directory -Force -Path $to | Out-Null
    Copy-Item "output\scan\$Map\*.jpg", "output\scan\$Map\map.json", "output\model\$Map\*" $to -Force
    $sheets = Join-Path $PSScriptRoot "maps-paper\$Map"
    New-Item -ItemType Directory -Force -Path $sheets | Out-Null
    Copy-Item "output\paper\$Map\*" $sheets -Force
    # The pictures show exactly the area of the model.
    $file = Join-Path $to 'model.json'
    $model = Get-Content $file -Raw | ConvertFrom-Json
    $model.sheet = [ordered]@{ minX = $model.minX; minZ = $model.minZ; width = $model.width; height = $model.height }
    [IO.File]::WriteAllText($file, ($model | ConvertTo-Json -Depth 5 -Compress))
}
finally { Pop-Location }
Write-Host "Done: $to"

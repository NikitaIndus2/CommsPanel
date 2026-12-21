$ErrorActionPreference = 'Stop'
$project = Join-Path $PSScriptRoot 'CommsPanel.csproj'
$output = Join-Path $PSScriptRoot 'dist'
& dotnet.exe publish $project -c Release -r win-x64 --self-contained true `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:EnableCompressionInSingleFile=true -p:DebugType=none -o $output
if ($LASTEXITCODE -ne 0) { throw "Сборка завершилась с кодом $LASTEXITCODE" }
Write-Output (Join-Path $output 'CommsPanel.exe')

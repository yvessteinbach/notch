$ErrorActionPreference = 'Stop'
Push-Location (Join-Path $PSScriptRoot '..')
try {
    $version = ([xml](Get-Content Notch.csproj -Raw)).SelectSingleNode('/Project/PropertyGroup/Version').InnerText
    $compiler = (Get-Command makensis.exe -ErrorAction SilentlyContinue).Source
    if (!$compiler) { $compiler = Join-Path ${env:ProgramFiles(x86)} 'NSIS\makensis.exe' }
    if (!(Test-Path $compiler)) { throw 'Install NSIS 3 to build Notch Setup.' }
    dotnet publish -c Release -f net10.0-windows10.0.19041.0 --self-contained -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=none -o dist/Notch
    if ($LASTEXITCODE) { throw 'Windows publish failed.' }
    & $compiler /WX "/DVERSION=$version" scripts\setup.nsi
    if ($LASTEXITCODE) { throw 'Windows setup build failed.' }
    Compress-Archive dist/Notch dist/Notch-windows-x64.zip -Force
} finally {
    Pop-Location
}

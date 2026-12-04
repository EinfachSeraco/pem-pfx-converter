# Builds the app and the installer:  powershell -ExecutionPolicy Bypass -File build.ps1
# Result: PEM-PFX-Converter-Setup.exe in the "dist" folder.
$ErrorActionPreference = 'Stop'
$root  = $PSScriptRoot
$build = Join-Path $root 'Build'
$dist  = Join-Path $root 'dist'

function Invoke-Step($title, [scriptblock]$cmd) {
    Write-Host "==> $title" -ForegroundColor Cyan
    & $cmd
    if ($LASTEXITCODE -ne 0) { throw "$title failed (exit code $LASTEXITCODE)." }
}

if (Test-Path $build) { Remove-Item -Recurse -Force $build }

Invoke-Step 'Publish app (self-contained, includes the .NET runtime)' {
    dotnet publish "$root\PemPfxConverter" -c Release -r win-x64 --self-contained true `
        -p:DebugType=none -p:SatelliteResourceLanguages=de -o "$build\app" --nologo -v q
}

Write-Host '==> Compress payload' -ForegroundColor Cyan
Add-Type -AssemblyName System.IO.Compression.FileSystem
[System.IO.Compression.ZipFile]::CreateFromDirectory("$build\app", "$build\payload.zip",
    [System.IO.Compression.CompressionLevel]::Optimal, $false)

Invoke-Step 'Build uninstaller' {
    dotnet build "$root\Installer" -c Release -p:Flavor=Uninstall -o "$build\uninst" --nologo -v q
}

Invoke-Step 'Build setup' {
    dotnet build "$root\Installer" -c Release -o "$build\setup" --nologo -v q
}

New-Item -ItemType Directory -Force $dist | Out-Null
$out = Join-Path $dist 'PEM-PFX-Converter-Setup.exe'
Copy-Item "$build\setup\PEM-PFX-Converter-Setup.exe" $out -Force
'{0}  ({1:N1} MB)' -f $out, ((Get-Item $out).Length / 1MB) | Write-Host -ForegroundColor Green

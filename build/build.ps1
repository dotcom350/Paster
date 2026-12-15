<#
.SYNOPSIS
  Builds Paster and its installer: artifacts\PasterSetup-<version>.exe (+ .sha256).

.EXAMPLE
  .\build\build.ps1
  .\build\build.ps1 -Version 1.4.1 -UpdateRepository "owner/paster"

.NOTES
  Code signing (strongly recommended: it is what makes Windows Defender / SmartScreen trust the app):
  set PASTER_SIGN_CERT (path to a .pfx) and PASTER_SIGN_PASSWORD, or PASTER_SIGN_THUMBPRINT for a
  certificate in the user store. signtool.exe must be installed (Windows SDK).
#>
param(
    [string]$Version = "",
    [string]$UpdateRepository = "",
    [string]$Configuration = "Release"
)
$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$art = Join-Path $root "artifacts"
$pub = Join-Path $art "publish\app"
$obj = Join-Path $art "obj"

# version: argument > Directory.Build.props
if (-not $Version) {
    [xml]$props = Get-Content (Join-Path $root "Directory.Build.props")
    $Version = ($props.Project.PropertyGroup.Version | Select-Object -First 1)
}
$common = @("-c", $Configuration, "-nologo", "-p:Version=$Version")
if ($UpdateRepository) { $common += "-p:UpdateRepository=$UpdateRepository" }
Write-Host "== Paster $Version" -ForegroundColor Cyan

if (Test-Path $art) { Remove-Item -Recurse -Force $art }
New-Item -ItemType Directory -Force $pub, $obj | Out-Null

function Invoke-Sign([string[]]$files) {
    $signtool = Get-Command signtool.exe -ErrorAction SilentlyContinue
    if (-not $signtool) {
        $signtool = Get-ChildItem "${env:ProgramFiles(x86)}\Windows Kits\10\bin\*\x64\signtool.exe" -ErrorAction SilentlyContinue | Sort-Object FullName | Select-Object -Last 1
    }
    if (-not ($env:PASTER_SIGN_CERT -or $env:PASTER_SIGN_THUMBPRINT)) { Write-Host "   (not signed: no certificate configured)" -ForegroundColor DarkYellow; return }
    if (-not $signtool) { Write-Warning "signtool.exe not found; skipping signing"; return }
    $path = if ($signtool.Source) { $signtool.Source } else { $signtool.FullName }
    $signArgs = @("sign", "/fd", "SHA256", "/tr", "http://timestamp.digicert.com", "/td", "SHA256", "/d", "Paster")
    if ($env:PASTER_SIGN_CERT) { $signArgs += @("/f", $env:PASTER_SIGN_CERT, "/p", $env:PASTER_SIGN_PASSWORD) }
    else { $signArgs += @("/sha1", $env:PASTER_SIGN_THUMBPRINT) }
    & $path @signArgs @files
    if ($LASTEXITCODE -ne 0) { throw "signing failed" }
}

Write-Host "-> publishing app"
dotnet publish (Join-Path $root "PASTER\Paster.csproj") @common -r win-x64 --self-contained false -o $pub
if ($LASTEXITCODE -ne 0) { throw "publish failed" }
Get-ChildItem $pub -Filter *.pdb | Remove-Item

Write-Host "-> building uninstaller"
$stub = Join-Path $obj "stub"
dotnet build (Join-Path $root "installer\Paster.Setup\Paster.Setup.csproj") @common -p:Payload= -o $stub
if ($LASTEXITCODE -ne 0) { throw "uninstaller build failed" }
Copy-Item (Join-Path $stub "PasterSetup.exe") (Join-Path $pub "Uninstall.exe")

Write-Host "-> signing app files"
Invoke-Sign @((Join-Path $pub "Paster.exe"), (Join-Path $pub "Paster.dll"), (Join-Path $pub "Uninstall.exe"))

Write-Host "-> packing payload"
$zip = Join-Path $obj "payload.zip"
Add-Type -AssemblyName System.IO.Compression.FileSystem
[IO.Compression.ZipFile]::CreateFromDirectory($pub, $zip, [IO.Compression.CompressionLevel]::Optimal, $false)

Write-Host "-> building installer"
$setupOut = Join-Path $obj "setup"
dotnet build (Join-Path $root "installer\Paster.Setup\Paster.Setup.csproj") @common "-p:Payload=$zip" --no-incremental -o $setupOut
if ($LASTEXITCODE -ne 0) { throw "installer build failed" }
$setup = Join-Path $art "PasterSetup-$Version.exe"
Copy-Item (Join-Path $setupOut "PasterSetup.exe") $setup
Invoke-Sign @($setup)

$hash = (Get-FileHash $setup -Algorithm SHA256).Hash.ToLowerInvariant()
Set-Content -Path "$setup.sha256" -Value "$hash  PasterSetup-$Version.exe" -Encoding ascii -NoNewline

$mb = [math]::Round((Get-Item $setup).Length / 1MB, 2)
Write-Host "== done: $setup ($mb MB)" -ForegroundColor Green
Write-Host "   sha256 $hash"

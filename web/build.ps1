# Builds the folder to copy onto a web server: dist\web
param([string]$Dotnet = 'dotnet')
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$out = Join-Path $root 'dist\web'
$stage = Join-Path $PSScriptRoot 'bin\publish'
if (Test-Path -LiteralPath $stage) { Remove-Item -LiteralPath $stage -Recurse -Force }
& $Dotnet publish (Join-Path $PSScriptRoot 'MyCursorPet.Web.csproj') -c Release -o $stage --nologo -v q
if ($LASTEXITCODE) { throw 'Web build failed. If the message mentions wasm-tools, run: dotnet workload install wasm-tools' }
if (Test-Path -LiteralPath $out) { Remove-Item -LiteralPath $out -Recurse -Force }
New-Item -ItemType Directory -Path (Split-Path $out) -Force | Out-Null
Move-Item -LiteralPath (Join-Path $stage 'wwwroot') -Destination $out
# The MIT licence of PawCursor requires its notice to travel with every copy.
Copy-Item -LiteralPath (Join-Path $root 'THIRD_PARTY_NOTICES.md') -Destination $out
$size = (Get-ChildItem -LiteralPath $out -Recurse -File -Filter *.br | Measure-Object Length -Sum).Sum
Write-Output ("Built: {0} ({1:N1} MB to download with Brotli)" -f $out, ($size / 1MB))

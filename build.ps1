param(
    [switch]$Test,
    [string]$GalleryDir = ''
)
$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
try {
    $compiler = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
    if (!(Test-Path -LiteralPath $compiler)) { throw '64-bit .NET Framework compiler required' }
    $out = 'dist'
    New-Item -ItemType Directory -Path $out -Force | Out-Null
    $sources = @('src\*.cs')
    $resources = @(Get-ChildItem -Path .\sounds\*.wav -File | Sort-Object Name | ForEach-Object {
        "/resource:$($_.FullName),$($_.Name)"
    })
    $resources += "/resource:$((Resolve-Path '.\src\brand_icon.png').Path),brand_icon.png"
    $exe = Join-Path $out 'MyCursorPet.exe'
    & $compiler /nologo /warn:4 /unsafe /codepage:65001 /optimize+ /platform:x64 /target:winexe /win32icon:src\app.ico "/out:$exe" @resources @sources
    if ($LASTEXITCODE) { throw 'Build failed. Close any running copy in dist before rebuilding.' }
    $fi = Get-Item -LiteralPath $exe
    Write-Output ("Built: {0} ({1:N0} bytes / {2:N1} KB)" -f $fi.FullName, $fi.Length, ($fi.Length / 1024.0))
    if ($Test) {
        $check = Start-Process -FilePath $exe -ArgumentList '--test' -WindowStyle Hidden -PassThru
        if (!$check.WaitForExit(90000)) { $check.Kill(); throw 'Test timed out' }
        if ($check.ExitCode -ne 0) { throw "Animation or audio test failed ($($check.ExitCode))" }
        Write-Output 'PASS: 24 3D chars / 5 sizes (incl Tiny) / swirl-to-dizzy / 16+ actions / 15 cues / 13 cursors (14 props) / 6 locales / hide-pet'
    }
    if (![string]::IsNullOrWhiteSpace($GalleryDir)) {
        New-Item -ItemType Directory -Path $GalleryDir -Force | Out-Null
        $gal = Start-Process -FilePath $exe -ArgumentList @('--dump-gallery', $GalleryDir) -WindowStyle Hidden -PassThru
        if (!$gal.WaitForExit(90000)) { $gal.Kill(); throw 'Gallery dump timed out' }
        if ($gal.ExitCode -ne 0) { throw "Gallery dump failed ($($gal.ExitCode))" }
        Write-Output "Gallery rendered to: $GalleryDir"
    }
    Get-FileHash $exe
} finally {
    Pop-Location
}

param(
    [switch]$Test,
    [string]$GalleryDir = '',
    [string]$OutPath = ''
)
$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
try {
    $compiler = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
    if (!(Test-Path -LiteralPath $compiler)) { throw '64-bit .NET Framework compiler required' }
    if ([string]::IsNullOrWhiteSpace($OutPath)) {
        $out = 'dist'
        New-Item -ItemType Directory -Path $out -Force | Out-Null
        $exe = Join-Path $out 'MyCursorPet.exe'
    } else {
        $parent = Split-Path -Path $OutPath -Parent
        if (![string]::IsNullOrWhiteSpace($parent)) {
            New-Item -ItemType Directory -Path $parent -Force | Out-Null
        }
        $exe = $OutPath
    }
    $sources = @('src\*.cs')
    $resources = @(Get-ChildItem -Path .\sounds\*.wav -File | Sort-Object Name | ForEach-Object {
        "/resource:$($_.FullName),$($_.Name)"
    })
    $resources += "/resource:$((Resolve-Path '.\src\brand_icon.png').Path),brand_icon.png"
    $manifestArgs = @()
    if (Test-Path -LiteralPath '.\src\app.manifest') {
        $manifestArgs += "/win32manifest:src\app.manifest"
    }
    $refs = @(
        '/r:System.IO.Compression.dll',
        '/r:System.IO.Compression.FileSystem.dll',
        '/r:System.Runtime.WindowsRuntime.dll',
        '/r:System.Net.Http.dll'
    )
    & $compiler /nologo /warn:4 /unsafe /codepage:65001 /optimize+ /platform:x64 /target:winexe /win32icon:src\app.ico @manifestArgs @refs "/out:$exe" @resources @sources
    if ($LASTEXITCODE) { throw 'Build failed. Close any running copy locking the target exe before rebuilding.' }
    $fi = Get-Item -LiteralPath $exe
    Write-Output ("Built: {0} ({1:N0} bytes / {2:N1} KB)" -f $fi.FullName, $fi.Length, ($fi.Length / 1024.0))
    if ($Test) {
        $sw = [System.Diagnostics.Stopwatch]::StartNew()
        $check = Start-Process -FilePath $exe -ArgumentList '--test' -WindowStyle Hidden -PassThru
        if (!$check.WaitForExit(120000)) { $check.Kill(); throw 'Test timed out' }
        $sw.Stop()
        if ($check.ExitCode -ne 0) { throw "Animation, GPU power, or audio test failed ($($check.ExitCode))" }
        Write-Output ("PASS ({0} ms): 42 3D chars / 12 GPU D3D11 powers / 36 props / 14 cursor roles / 28 gestures / 20 locales / 11 Suite checks (QR, GIF89a, Vector+Blur, Scroll, Offline OCR, Ruler, Clipboard, Pomodoro, Notes, PetPack v2, MultiPet)" -f $sw.ElapsedMilliseconds)
    }
    if (![string]::IsNullOrWhiteSpace($GalleryDir)) {
        New-Item -ItemType Directory -Path $GalleryDir -Force | Out-Null
        $gal = Start-Process -FilePath $exe -ArgumentList @('--dump-gallery', $GalleryDir) -WindowStyle Hidden -PassThru
        if (!$gal.WaitForExit(120000)) { $gal.Kill(); throw 'Gallery dump timed out' }
        if ($gal.ExitCode -ne 0) { throw "Gallery dump failed ($($gal.ExitCode))" }
        Write-Output "Gallery rendered to: $GalleryDir"
    }
    Get-FileHash $exe
} finally {
    Pop-Location
}

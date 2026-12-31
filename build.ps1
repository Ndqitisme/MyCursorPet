param(
    [switch]$Test,
    [string]$GalleryDir = '',
    [string]$OutPath = '',
    [string]$Version = ''  # a release passes its tag; otherwise the number in src\app.manifest is used
)
$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
$stamp = Join-Path ([IO.Path]::GetTempPath()) ('MyCursorPet-build-' + [guid]::NewGuid().ToString('N'))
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

    # One number for the file properties and the manifest, so neither can drift from the release.
    $manifest = [IO.File]::ReadAllText((Resolve-Path '.\src\app.manifest').Path)
    $identity = [regex]'(?<=<assemblyIdentity version=")[\d.]+(?=" name="MyCursorPet\.3D")'
    if (!$identity.IsMatch($manifest)) { throw 'src\app.manifest has no version for MyCursorPet.3D' }
    if ([string]::IsNullOrWhiteSpace($Version)) { $Version = $identity.Match($manifest).Value }
    if ($Version -notmatch '^v?(\d+(?:\.\d+){0,3})(-[0-9A-Za-z.-]+)?$') { throw "Not a version number: $Version" }
    $numbers = @($Matches[1].Split('.')) + @('0', '0', '0') | Select-Object -First 4
    $fileVersion = $numbers -join '.'
    $productVersion = ($numbers[0..2] -join '.') + $Matches[2]
    New-Item -ItemType Directory -Path $stamp -Force | Out-Null
    $manifestPath = Join-Path $stamp 'app.manifest'
    $versionPath = Join-Path $stamp 'AssemblyVersion.cs'
    [IO.File]::WriteAllText($manifestPath, $identity.Replace($manifest, $fileVersion, 1))
    [IO.File]::WriteAllLines($versionPath, [string[]]@(
        "[assembly: System.Reflection.AssemblyVersion(`"$fileVersion`")]",
        "[assembly: System.Reflection.AssemblyFileVersion(`"$fileVersion`")]",
        "[assembly: System.Reflection.AssemblyInformationalVersion(`"$productVersion`")]"
    ))
    $refs = @(
        '/r:System.IO.Compression.dll',
        '/r:System.IO.Compression.FileSystem.dll',
        '/r:System.Runtime.WindowsRuntime.dll',
        '/r:System.Net.Http.dll'
    )
    & $compiler /nologo /warn:4 /unsafe /codepage:65001 /optimize+ /platform:x64 /target:winexe /win32icon:src\app.ico "/win32manifest:$manifestPath" @refs "/out:$exe" @resources @sources $versionPath
    if ($LASTEXITCODE) { throw 'Build failed. Close any running copy locking the target exe before rebuilding.' }
    $fi = Get-Item -LiteralPath $exe
    Write-Output ("Built: {0} ({1:N0} bytes / {2:N1} KB)" -f $fi.FullName, $fi.Length, ($fi.Length / 1024.0))
    $info = $fi.VersionInfo
    Write-Output ("Identity: {0} {1} | {2} | {3}" -f $info.FileDescription, $info.ProductVersion, $info.CompanyName, $info.LegalCopyright)
    if ($info.FileVersion -ne $fileVersion -or $info.ProductVersion -ne $productVersion -or
        !$info.FileDescription -or !$info.ProductName -or !$info.CompanyName -or !$info.LegalCopyright) {
        throw 'The built exe does not carry its name, publisher and version'
    }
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
    if (Test-Path -LiteralPath $stamp) { Remove-Item -LiteralPath $stamp -Recurse -Force }
    Pop-Location
}

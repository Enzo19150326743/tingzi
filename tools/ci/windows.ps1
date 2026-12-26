#requires -Version 7.0
# No recording, system hotkey registration, or desktop interaction.
$ErrorActionPreference = 'Stop'
if (-not $IsWindows -or -not [Environment]::Is64BitProcess) { throw 'Run this check with x64 pwsh on Windows.' }
$root = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
$framework = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319'
$csc = Join-Path $framework 'csc.exe'
$versionText = Get-Content -LiteralPath (Join-Path $root 'src/Version.cs') -Raw
$version = [regex]::Match($versionText, 'AssemblyVersion\("(\d+\.\d+\.\d+)\.0"\)').Groups[1].Value
if (-not $version -or -not $versionText.Contains("AssemblyFileVersion(`"$version.0`")")) { throw 'Check src/Version.cs' }
$stage = Join-Path $root ('.build/windows-ci/' + [guid]::NewGuid().ToString('N'))
$release = Join-Path $root '.build/release'
$package = "tingzi-$version-win-x64.zip"
foreach ($sub in @('app/model','src','tools','tests/samples','docs/licenses')) {
    [void][IO.Directory]::CreateDirectory((Join-Path $stage $sub))
}
# Work in a fresh tree even when run locally alongside a real app and preferences.
foreach ($pattern in @('src/*.cs','src/Ting.ico','src/Build.ps1','tools/Package.ps1',
    'tests/*.cs','tests/Run.ps1','tests/samples/*.wav','docs/licenses/*.txt',
    'docs/使用说明.txt','docs/界面预览.png')) {
    Copy-Item -Path (Join-Path $root $pattern) -Destination (Join-Path $stage (Split-Path $pattern -Parent))
}
$runtime = @('onnxruntime.dll','sherpa-onnx-c-api.dll','model/tokens.txt',
    'model/encoder-epoch-99-avg-1.int8.onnx','model/decoder-epoch-99-avg-1.onnx',
    'model/joiner-epoch-99-avg-1.int8.onnx')
$licenses = @('LICENSE-onnxruntime.txt','LICENSE-sherpa-onnx.txt','LICENSE-X-ASR.txt')
$expected = $runtime + $licenses + @('听字.exe','使用说明.txt','界面预览.png','preferences.json')
function Assert-Exit([string]$step) {
    if ($LASTEXITCODE -ne 0) { throw "$step failed (exit $LASTEXITCODE)" }
}
function Read-Package([string]$zip, [string]$directory, [string]$expectedVersion) {
    $archive = [IO.Compression.ZipFile]::OpenRead($zip)
    try {
        $names = @($archive.Entries | ForEach-Object { $_.FullName })
        if ($names.Count -ne $expected.Count -or (Compare-Object $expected $names -CaseSensitive)) {
            throw "Unexpected package contents in $zip"
        }
        foreach ($entry in $archive.Entries) {
            if ($entry.Length -le 0) { throw "Empty file $($entry.FullName)" }
        }
    } finally { $archive.Dispose() }
    [IO.Compression.ZipFile]::ExtractToDirectory($zip, $directory)
    $settings = [IO.File]::ReadAllText((Join-Path $directory 'preferences.json'))
    if ($settings -cne '{"Key":131139,"Protect":false,"HideIdle":false,"X":-1,"Y":-1}') {
        throw 'Unexpected defaults or user preferences in ZIP'
    }
    if (-not [IO.File]::ReadAllText((Join-Path $directory '使用说明.txt')).Contains("听字 $expectedVersion")) {
        throw "Incorrect manual version in $zip"
    }
    & $smoke (Join-Path $directory '听字.exe') "$expectedVersion.0" (Join-Path $stage 'tests/samples/q0.wav')
    Assert-Exit "Packaged EXE test $zip"
    Write-Host "PASS $zip ($($names.Count) files)"
}
Push-Location -LiteralPath $stage
try {
    $smoke = Join-Path $stage 'WindowsSmoke.exe'
    # Framework csc treats a forward slash as the start of an option.
    $smokeSource = (Get-Item -LiteralPath (Join-Path $stage 'tests\WindowsSmoke.cs')).FullName
    & $csc /nologo /optimize+ /platform:x64 /codepage:65001 "/out:$smoke" /r:System.Xaml.dll `
        "/r:$framework\WPF\PresentationFramework.dll" "/r:$framework\WPF\PresentationCore.dll" `
        "/r:$framework\WPF\WindowsBase.dll" $smokeSource
    Assert-Exit 'Compile package checks'

    $oldZip = Join-Path $stage 'published.zip'
    $published = Join-Path $stage 'published'
    & curl.exe --fail --location --silent --show-error --retry 3 --max-time 240 --output $oldZip `
        'https://github.com/Enzo19150326743/tingzi/releases/download/v1.3.0/tingzi-1.3.0-win-x64.zip'
    Assert-Exit 'Download pinned Windows distribution'
    if ((Get-FileHash -LiteralPath $oldZip -Algorithm SHA256).Hash -ne 'a975a5b0242723d0dc341e51cde7180f45f1d13dc73e76122a224cf8d502f140') {
        throw 'Published ZIP hash mismatch'
    }
    Read-Package $oldZip $published '1.3.0'
    foreach ($file in $runtime) {
        Copy-Item -LiteralPath (Join-Path $published $file) -Destination (Join-Path $stage "app/$file")
    }
    & ./src/Build.ps1
    Assert-Exit 'Build Windows application'
    & ./tests/Run.ps1
    Assert-Exit 'Run .NET Framework and ASR tests'
    $archivePath = Join-Path $stage $package
    & ./tools/Package.ps1 -Destination $archivePath
    $verified = Join-Path $stage 'verified'
    Read-Package $archivePath $verified $version
    foreach ($file in $expected) {
        if ($file -eq 'preferences.json') { continue }
        $origin = if ($runtime -contains $file) { Join-Path $published $file }
            elseif ($licenses -contains $file) { Join-Path $stage "docs/licenses/$file" }
            elseif ($file -eq '听字.exe') { Join-Path $stage "app/$file" }
            else { Join-Path $stage "docs/$file" }
        if ((Get-FileHash -LiteralPath $origin).Hash -ne (Get-FileHash -LiteralPath (Join-Path $verified $file)).Hash) {
            throw "Changed file in output archive: $file"
        }
    }
    [void][IO.Directory]::CreateDirectory($release)
    $target = Join-Path $release $package
    Move-Item -LiteralPath $archivePath -Destination $target -Force
    Write-Host "PASS Windows package $package SHA256 $((Get-FileHash -LiteralPath $target).Hash)"
} finally { Pop-Location }

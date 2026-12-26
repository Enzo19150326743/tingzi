$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
$src=Join-Path $root 'src'
if(!(Test-Path -LiteralPath "$root\app\model\tokens.txt")){throw '请先从听字的 GitHub Releases 下载 Windows 便携版，解压到 app 目录。'}
$build=Join-Path $root '.build'
[IO.Directory]::CreateDirectory($build) | Out-Null
$exe=Join-Path $build 'TingChecks.exe'
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /optimize+ /platform:x64 /define:TEST /r:System.Runtime.Serialization.dll "/out:$exe" "$src\Abi.cs" "$src\Recognition.cs" "$src\Utterance.cs" "$src\Desktop.cs" "$src\CopyKeys.cs" "$src\Replay.cs" "$PSScriptRoot\CopyKeysChecks.cs" "$PSScriptRoot\Checks.cs"
if($LASTEXITCODE -ne 0){throw '测试编译失败'}
& $exe $root
if($LASTEXITCODE -ne 0){throw '回归检查未通过'}

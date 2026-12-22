param([string]$Destination = (Join-Path (Split-Path -Parent $PSScriptRoot) 'app'))
$ErrorActionPreference='Stop'
$fw=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
if(!(Test-Path -LiteralPath $Destination -PathType Container)){New-Item -ItemType Directory -Path $Destination -ErrorAction Stop | Out-Null}
$flags=@('/nologo','/platform:x64','/target:winexe','/optimize+','/unsafe',
         '/r:System.Xaml.dll','/r:System.Windows.Forms.dll','/r:System.Drawing.dll',
         '/r:System.Runtime.Serialization.dll',"/r:$fw\WPF\PresentationFramework.dll",
         "/r:$fw\WPF\PresentationCore.dll","/r:$fw\WPF\WindowsBase.dll",
         "/r:$fw\WPF\UIAutomationTypes.dll","/resource:$PSScriptRoot\..\tests\samples\q0.wav,Ting.sample.wav",
         "/win32icon:$PSScriptRoot\Ting.ico",
         "/out:$Destination\听字.exe")
$sourceFiles=(Get-ChildItem -LiteralPath $PSScriptRoot -Filter '*.cs' -File).FullName
& "$fw\csc.exe" @flags @sourceFiles
if($LASTEXITCODE -ne 0){throw '编译失败，请先退出正在运行的听字。'}

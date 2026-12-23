# Optional audio integration test. Plays quiet synthetic samples.
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
$fw=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$exe=Join-Path $root ("app\DualTest-"+[Guid]::NewGuid().ToString("N")+".exe")
Push-Location -LiteralPath $root
try{
  if(!(Test-Path -LiteralPath 'app\model\tokens.txt')){throw '需要本地模型和运行库'}
  $flags=@('/nologo','/platform:x64','/target:exe','/main:Isolated','/optimize+','/unsafe',
    '/r:System.Xaml.dll','/r:System.Windows.Forms.dll','/r:System.Drawing.dll','/r:System.Runtime.Serialization.dll',
    "/r:$fw\WPF\PresentationFramework.dll","/r:$fw\WPF\PresentationCore.dll","/r:$fw\WPF\WindowsBase.dll",
    "/r:$fw\WPF\UIAutomationTypes.dll","/out:$exe")
  $files=(Get-ChildItem -LiteralPath "$root\src" -Filter '*.cs' -File).FullName
  & "$fw\csc.exe" @flags @files "$PSScriptRoot\DualFlow.cs"
  if($LASTEXITCODE){throw '测试编译失败'}
  & $exe
  if($LASTEXITCODE){throw '两次粘贴键测试失败'}
}finally{
  Pop-Location
  if(Test-Path -LiteralPath $exe){Remove-Item -LiteralPath $exe}
}

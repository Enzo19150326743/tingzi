param([string]$Destination = (Join-Path (Split-Path -Parent $PSScriptRoot) '.build\tingzi-win-x64.zip'))
$ErrorActionPreference='Stop'
$base=Split-Path -Parent $PSScriptRoot
$files=@(
 'app\听字.exe',
 'app\onnxruntime.dll',
 'app\sherpa-onnx-c-api.dll',
 'app\model\tokens.txt',
 'app\model\encoder-epoch-99-avg-1.int8.onnx',
 'app\model\decoder-epoch-99-avg-1.onnx',
 'app\model\joiner-epoch-99-avg-1.int8.onnx',
 'docs\licenses\LICENSE-onnxruntime.txt',
 'docs\licenses\LICENSE-sherpa-onnx.txt',
 'docs\使用说明.txt',
 'docs\界面预览.png'
)
foreach($name in $files){if(!(Test-Path -LiteralPath (Join-Path $base $name) -PathType Leaf)){throw "文件缺失 $name"}}
Add-Type -AssemblyName System.IO.Compression.FileSystem
$zipPath=$ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Destination)
[IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($zipPath)) | Out-Null
$archive=[IO.Compression.ZipFile]::Open($zipPath,[IO.Compression.ZipArchiveMode]::Create)
try {
 foreach($name in $files) {
  $key=$name.Replace('app\','').Replace('docs\licenses\','').Replace('docs\','').Replace('\','/')
  [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive,(Join-Path $base $name),$key,[IO.Compression.CompressionLevel]::Optimal) | Out-Null
 }
} finally {$archive.Dispose()}
Get-FileHash -LiteralPath $zipPath -Algorithm SHA256

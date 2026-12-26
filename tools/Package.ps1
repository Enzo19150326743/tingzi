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
 'docs\licenses\LICENSE-X-ASR.txt',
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
 # Use a clean TwoStep preset. Never read the machine's own preferences.
 $profileEntry=$archive.CreateEntry('preferences.json')
 $stream=$profileEntry.Open()
 try {
  $bytes=[Text.Encoding]::UTF8.GetBytes('{"Key":131139,"Protect":false,"HideIdle":false,"X":-1,"Y":-1}')
  $stream.Write($bytes,0,$bytes.Length)
 } finally {$stream.Dispose()}
} finally {$archive.Dispose()}
Get-FileHash -LiteralPath $zipPath -Algorithm SHA256

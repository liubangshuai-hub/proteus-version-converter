$ErrorActionPreference = 'Stop'
$compiler = @('Framework64','Framework') | ForEach-Object {
    Join-Path $env:windir "Microsoft.NET\$_\v4.0.30319\csc.exe"
} | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
if (-not $compiler) { throw '未找到 .NET Framework C# 编译器。' }
$out = Join-Path $PSScriptRoot 'build'
New-Item -ItemType Directory -Force -Path $out | Out-Null
$program = Join-Path $out 'Proteus工程降版助手.exe'
$sources = Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot '源码\v2') -Filter '*.cs' -File
& $compiler /nologo /codepage:65001 /target:winexe /optimize+ /platform:anycpu /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll "/out:$program" $sources.FullName
if ($LASTEXITCODE -ne 0) { throw '编译失败。' }
Write-Output $program

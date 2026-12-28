#requires -Version 5.1
<#
.SYNOPSIS
  Builds Battery Charge Limit 1.1.0 for Windows.

.DESCRIPTION
  No Visual Studio, .NET SDK, Node.js, Go or Rust is required. Everything is plain
  C# 5 compiled with the in-box .NET Framework 4.8 compiler.

  Output:
    dist\BatteryChargeLimit-Setup-1.1.0.exe   single-file Fluent installer (app + CLI + LICENSE + DISCLAIMER embedded)
    dist\README.md, LICENSE, DISCLAIMER.md, docs\   documentation, license and screenshots
    BatteryChargeLimit-Windows-v1.1.0.zip      release archive
#>
[CmdletBinding()]
param([switch]$SkipZip)

$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$src = Join-Path $root 'src'
$assets = Join-Path $root 'assets'
$docs = Join-Path $root 'docs'
$build = Join-Path $root 'build'
$dist = Join-Path $root 'dist'
$version = '1.1.0'

$cscCandidates = @(
    (Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'),
    (Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe')
)
$csc = $cscCandidates | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
if (-not $csc) { throw '未找到 .NET Framework 4.x 的 csc.exe。Windows 10/11 应自带。' }

$icon = Join-Path $assets 'app.ico'
$license = Join-Path $root 'LICENSE'
$disclaimer = Join-Path $root 'DISCLAIMER.md'
foreach ($required in @($icon, $license, $disclaimer, (Join-Path $src 'app.manifest'), (Join-Path $src 'cli.manifest'), (Join-Path $src 'setup.manifest'))) {
    if (-not (Test-Path -LiteralPath $required)) { throw "缺少构建输入：$required" }
}
if (-not (Test-Path -LiteralPath $docs)) { throw "缺少 docs 目录：$docs" }

# Fresh staging directories so no stale binaries or docs survive a rebuild.
foreach ($d in @($build, $dist)) {
    if (Test-Path -LiteralPath $d) { Remove-Item -LiteralPath $d -Recurse -Force }
    New-Item -ItemType Directory -Force -Path $d | Out-Null
}

$core = @(Get-ChildItem -LiteralPath (Join-Path $src 'Core') -Filter '*.cs' | ForEach-Object { $_.FullName })
$ui = @(Get-ChildItem -LiteralPath (Join-Path $src 'Ui') -Filter '*.cs' | ForEach-Object { $_.FullName })
$gui = @(Get-ChildItem -LiteralPath (Join-Path $src 'Gui') -Filter '*.cs' | ForEach-Object { $_.FullName })
$cli = @(Get-ChildItem -LiteralPath (Join-Path $src 'Cli') -Filter '*.cs' | ForEach-Object { $_.FullName })
$setup = @(Get-ChildItem -LiteralPath (Join-Path $src 'Setup') -Filter '*.cs' | ForEach-Object { $_.FullName })
$assemblyInfo = @(Join-Path $src 'AssemblyInfo.cs')

$commonRefs = @(
    '/reference:System.dll',
    '/reference:System.Core.dll',
    '/reference:System.Management.dll',
    '/reference:System.ServiceProcess.dll',
    '/reference:System.Web.Extensions.dll',
    '/reference:System.Security.dll'
)
$guiRefs = $commonRefs + @('/reference:System.Drawing.dll', '/reference:System.Windows.Forms.dll', '/reference:Microsoft.CSharp.dll')

function Invoke-Csc {
    param([string[]]$CscArgs)
    & $csc @CscArgs
    if ($LASTEXITCODE -ne 0) { throw "csc 编译失败（退出码 $LASTEXITCODE）" }
}

$cliOut = Join-Path $build 'bcl.exe'
$guiOut = Join-Path $build 'BatteryChargeLimit.exe'
$setupOut = Join-Path $dist "BatteryChargeLimit-Setup-$version.exe"

Write-Host '[1/5] 编译命令行工具 bcl.exe ...'
Invoke-Csc -CscArgs (@(
    '/nologo', '/target:exe', '/platform:anycpu', '/optimize+', '/codepage:65001', '/utf8output',
    "/out:$cliOut", "/win32manifest:$(Join-Path $src 'cli.manifest')", "/win32icon:$icon"
) + $commonRefs + $core + $cli + $assemblyInfo)

Write-Host '[2/5] 编译 Fluent 图形界面 BatteryChargeLimit.exe ...'
Invoke-Csc -CscArgs (@(
    '/nologo', '/target:winexe', '/platform:anycpu', '/optimize+', '/codepage:65001', '/utf8output',
    "/out:$guiOut", "/win32manifest:$(Join-Path $src 'app.manifest')", "/win32icon:$icon",
    "/resource:$icon,BatteryChargeLimit.app.ico"
) + $guiRefs + $core + $ui + $gui + $assemblyInfo)

Write-Host '[3/5] 编译单文件安装程序 BatteryChargeLimit-Setup-1.1.0.exe ...'
Invoke-Csc -CscArgs (@(
    '/nologo', '/target:winexe', '/platform:anycpu', '/optimize+', '/codepage:65001', '/utf8output',
    "/out:$setupOut", "/win32manifest:$(Join-Path $src 'setup.manifest')", "/win32icon:$icon",
    "/resource:$icon,BatteryChargeLimit.app.ico",
    "/resource:$guiOut,Payload.BatteryChargeLimit.exe",
    "/resource:$cliOut,Payload.bcl.exe",
    "/resource:$license,Payload.LICENSE",
    "/resource:$disclaimer,Payload.DISCLAIMER.md"
) + $guiRefs + $core + $ui + $setup)

Write-Host '[4/5] 整理文档与截图 ...'
Copy-Item -LiteralPath (Join-Path $root 'README.md') -Destination (Join-Path $dist 'README.md') -Force
Copy-Item -LiteralPath $license -Destination (Join-Path $dist 'LICENSE') -Force
Copy-Item -LiteralPath $disclaimer -Destination (Join-Path $dist 'DISCLAIMER.md') -Force
Copy-Item -LiteralPath $docs -Destination (Join-Path $dist 'docs') -Recurse -Force

$hashLines = @()
$distPrefix = $dist.TrimEnd('\') + '\'
Get-ChildItem -LiteralPath $dist -File -Recurse | Where-Object { $_.Name -ne 'SHA256SUMS.txt' } | Sort-Object FullName | ForEach-Object {
    $hash = (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
    $relative = $_.FullName.Substring($distPrefix.Length).Replace('\', '/')
    $hashLines += "$hash  $relative"
}
$hashLines | Set-Content -LiteralPath (Join-Path $dist 'SHA256SUMS.txt') -Encoding ASCII

if (-not $SkipZip) {
    Write-Host '[5/5] 打包发布压缩包 ...'
    $zip = Join-Path $root "BatteryChargeLimit-Windows-v$version.zip"
    if (Test-Path -LiteralPath $zip) { Remove-Item -LiteralPath $zip -Force }
    Compress-Archive -Path (Join-Path $dist '*') -DestinationPath $zip -CompressionLevel Optimal
    $zipHash = (Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash.ToLowerInvariant()
    Write-Host "  $zip"
    Write-Host "  SHA-256: $zipHash"
} else {
    Write-Host '[5/5] 跳过压缩包（-SkipZip）'
}

Write-Host ''
Write-Host '构建完成：'
Get-ChildItem -LiteralPath $dist -File | Select-Object Name, Length | Format-Table -AutoSize | Out-String | Write-Host

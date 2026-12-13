<#
  便携版 zip：解压即可运行（不需要安装、不需要管理员权限）。
  用法： powershell -NoProfile -File installer\build-portable.ps1 [-Version 1.1.0]
#>
param([string]$Version)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'common.ps1')

$root = Split-Path $PSScriptRoot -Parent
$proj = Join-Path $root 'desktop\YouypSniper\YouypSniper.csproj'
if (-not $Version) { $Version = Get-ProjectVersion $proj }
$stage = Join-Path $root 'dist\portable-src'

"版本 $Version"
Stop-RunningApp

"[1/3] 发布"
Publish-App $proj $stage
Prepare-Stage $stage (Join-Path $root 'config.example.json')

"[2/3] 打包 zip"
$dist = Join-Path $root 'dist'
New-Item -ItemType Directory -Force $dist | Out-Null
$zip = Join-Path $dist "youyp-sniper-$Version.zip"
Remove-Item $zip -Force -ErrorAction SilentlyContinue
Compress-Archive -Path (Join-Path $stage '*') -DestinationPath $zip -Force

"[3/3] 完成"
$mb = [math]::Round((Get-Item $zip).Length / 1MB, 1)
"  $zip  ($mb MB)"
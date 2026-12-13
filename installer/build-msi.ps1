<#
  MSI 安装包：按用户安装到 %LOCALAPPDATA%\Programs\YouypSniper，带开始菜单/桌面快捷方式。
  依赖 installer\tools\wix（WiX 3.11 绿色版）：powershell -NoProfile -File installer\fetch-wix.ps1
  用法： powershell -NoProfile -File installer\build-msi.ps1 [-Version 1.1.0]
#>
param([string]$Version)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'common.ps1')

$root = Split-Path $PSScriptRoot -Parent
$proj = Join-Path $root 'desktop\YouypSniper\YouypSniper.csproj'
if (-not $Version) { $Version = Get-ProjectVersion $proj }
$wix = Join-Path $PSScriptRoot 'tools\wix'
if (-not (Test-Path (Join-Path $wix 'candle.exe'))) {
  throw '缺少 WiX：先运行 installer\fetch-wix.ps1'
}
$stage = Join-Path $PSScriptRoot 'staging'

"版本 $Version"
Stop-RunningApp

"[1/5] 发布到 staging"
Publish-App $proj $stage
Prepare-Stage $stage (Join-Path $root 'config.example.json')

"[2/5] 采集文件清单"
& (Join-Path $wix 'heat.exe') dir $stage -cg AppFiles -dr INSTALLFOLDER -gg -g1 -sfrag -sreg -scom -ke -srd `
    -var var.StagingDir -out (Join-Path $PSScriptRoot 'files.wxs') | Out-Null
if ($LASTEXITCODE -ne 0) { throw 'heat 失败' }

Push-Location $PSScriptRoot
try {
  "[3/5] 编译 wixobj"
  Get-ChildItem '*.wixobj' -File | Remove-Item -Force -ErrorAction SilentlyContinue
  # 注意：-d 参数必须整体加引号，否则 PowerShell 会把带点的值拆成两个参数
  & (Join-Path $wix 'candle.exe') -nologo -ext WixUIExtension "-dStagingDir=$stage" "-dVer=$Version" product.wxs files.wxs
  if ($LASTEXITCODE -ne 0) { throw 'candle 失败' }

  "[4/5] 链接 msi"
  Remove-Item 'youyp-sniper.msi' -Force -ErrorAction SilentlyContinue
  & (Join-Path $wix 'light.exe') -nologo -sval -ext WixUIExtension -loc zh-CN.wxl -cultures:zh-CN `
      product.wixobj files.wixobj -o youyp-sniper.msi
  if ($LASTEXITCODE -ne 0) { throw 'light 失败' }
}
finally { Pop-Location }

"[5/5] 复制到 dist"
$dist = Join-Path $root 'dist'
New-Item -ItemType Directory -Force $dist | Out-Null
$out = Join-Path $dist "youyp-sniper-$Version.msi"
Copy-Item (Join-Path $PSScriptRoot 'youyp-sniper.msi') $out -Force
$mb = [math]::Round((Get-Item $out).Length / 1MB, 1)
"  $out  ($mb MB)"
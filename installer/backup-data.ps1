<#
  1.0.x（WPF 版）升级到 1.1.0 时的运行数据保护。

  旧版 MSI 卸载时会把整个安装目录删掉，所以「直接装 1.1.0」会连账号、任务、缓存一起清空。
  升级步骤：
    1) powershell -NoProfile -File installer\backup-data.ps1
    2) 安装 dist\youyp-sniper-1.1.0.msi（旧版会被自动卸掉）
    3) powershell -NoProfile -File installer\backup-data.ps1 -Restore

  1.1.0 起卸载不再删除账号/任务/缓存，以后升级不用再走这一步。
#>
param([switch]$Restore, [string]$Dir)
$ErrorActionPreference = 'Stop'

$install = Join-Path $env:LOCALAPPDATA 'Programs\YouypSniper'
if (-not $Dir) { $Dir = Join-Path $env:USERPROFILE 'YouypSniper-data-backup' }
$items = 'accounts', 'tasks', 'cache', 'device', 'config.json'

if ($Restore) {
  if (-not (Test-Path $Dir)) { throw "备份目录不存在：$Dir" }
  if (-not (Test-Path $install)) { throw "安装目录不存在：$install（先装新版）" }
  foreach ($n in $items) {
    $src = Join-Path $Dir $n
    if (-not (Test-Path $src)) { continue }
    $dst = Join-Path $install $n
    Remove-Item $dst -Recurse -Force -ErrorAction SilentlyContinue
    Copy-Item $src $dst -Recurse -Force
  }
  "已恢复到 $install"
}
else {
  if (-not (Test-Path $install)) { throw "安装目录不存在：$install" }
  New-Item -ItemType Directory -Force $Dir | Out-Null
  $n = 0
  foreach ($item in $items) {
    $src = Join-Path $install $item
    if (-not (Test-Path $src)) { continue }
    Copy-Item $src (Join-Path $Dir $item) -Recurse -Force
    $n++
  }
  "已备份 $n 项到 $Dir"
}
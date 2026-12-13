# YouypSniper 一键构建：编译 + 便携版 zip（加 -Msi 顺便打 MSI，需要 WiX）
param([switch]$Msi)
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
$proj = Join-Path $PSScriptRoot 'desktop\YouypSniper\YouypSniper.csproj'

Write-Host '[1/2] 编译'
dotnet build $proj -c Release -v q --nologo
if ($LASTEXITCODE -ne 0) { throw '编译失败' }

Write-Host '[2/2] 打包便携版'
& (Join-Path $PSScriptRoot 'installer\build-portable.ps1')

if ($Msi) {
  Write-Host '[附加] 打包 MSI'
  & (Join-Path $PSScriptRoot 'installer\build-msi.ps1')
}

# 给 release 附一份校验和
$ver = [regex]::Match((Get-Content $proj -Raw), '<Version>([^<]+)</Version>').Groups[1].Value
$dist = Join-Path $PSScriptRoot 'dist'
$sums = Get-ChildItem $dist -File -Filter "youyp-sniper-$ver.*" |
        Sort-Object Name |
        ForEach-Object { '{0}  {1}' -f (Get-FileHash $_.FullName -Algorithm SHA256).Hash.ToLower(), $_.Name }
$sums | Set-Content (Join-Path $dist 'SHA256SUMS.txt') -Encoding ascii
Write-Host ('校验和：' + (Join-Path $dist 'SHA256SUMS.txt'))

Write-Host ''
Write-Host '开发时直接跑： dotnet run --project desktop\YouypSniper'
Write-Host ('产物目录：     ' + (Join-Path $PSScriptRoot 'dist'))
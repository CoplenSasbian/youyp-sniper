# 下载 WiX 3.11 绿色版（candle/light/heat）到 installer\tools\wix
$ErrorActionPreference = 'Stop'
$tools = Join-Path $PSScriptRoot 'tools'
$dest = Join-Path $tools 'wix'
if (Test-Path (Join-Path $dest 'candle.exe')) { "已存在：$dest"; exit 0 }
New-Item -ItemType Directory -Force $tools | Out-Null
$url = 'https://github.com/wixtoolset/wix3/releases/download/wix3112rtm/wix311-binaries.zip'
$zip = Join-Path $tools 'wix.zip'
"下载 $url"
Invoke-WebRequest -Uri $url -OutFile $zip -UseBasicParsing
Expand-Archive -Path $zip -DestinationPath $dest -Force
Remove-Item $zip -Force
"已解压到 $dest"
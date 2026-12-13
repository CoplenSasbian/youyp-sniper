# 打包脚本公共部分：版本号、停进程、发布、清理 staging（被 build-msi / build-portable 点引用）
Set-StrictMode -Version Latest

function Get-ProjectVersion {
  param([string]$Proj)
  $m = Select-String -Path $Proj -Pattern '<Version>([^<]+)</Version>'
  if (-not $m) { throw "csproj 里找不到 <Version>：$Proj" }
  return $m.Matches[0].Groups[1].Value.Trim()
}

function Stop-RunningApp {
  foreach ($n in @('uuyp-sniper', 'uuyp-sniper-av')) {
    Get-Process $n -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
  }
  Start-Sleep -Milliseconds 300
}

# 发布成 win-x64 框架依赖版（只带 Windows 的 Skia/HarfBuzz 原生库，约 26MB）
function Publish-App {
  param([string]$Proj, [string]$Out)
  Remove-Item $Out -Recurse -Force -ErrorAction SilentlyContinue
  New-Item -ItemType Directory -Force $Out | Out-Null
  dotnet publish $Proj -c Release -r win-x64 --self-contained false -o $Out --nologo -v q
  if ($LASTEXITCODE -ne 0) { throw "dotnet publish 失败（退出码 $LASTEXITCODE）" }
}

# 去掉调试/本机运行痕迹。注意：不打包 config.json（只有 config.example.json），
# 否则升级时安装包会用默认配置覆盖用户改过的设置；程序找不到 config.json 会自己用示例 + 保存。
function Prepare-Stage {
  param([string]$Stage)
  Get-ChildItem $Stage -Filter '*.pdb' -File | Remove-Item -Force -ErrorAction SilentlyContinue
  foreach ($f in 'startup.log', 'notify.log', 'shellopen.log', 'config.json') {
    Remove-Item (Join-Path $Stage $f) -Force -ErrorAction SilentlyContinue
  }
  foreach ($d in 'accounts', 'tasks', 'cache', 'device') {
    Remove-Item (Join-Path $Stage $d) -Recurse -Force -ErrorAction SilentlyContinue
  }
  if (-not (Test-Path (Join-Path $Stage 'config.example.json'))) {
    throw "staging 里缺少 config.example.json"
  }
}
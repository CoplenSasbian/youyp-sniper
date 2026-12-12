#!/usr/bin/env bash
# 一键重建安装包：dotnet build → 重新组装 staging → heat → candle → light
# 依赖：installer/tools/wix（WiX 3.11 绿色版，先跑 fetch-wix.sh）
set -euo pipefail
cd "$(dirname "$0")/.."
ROOT="$(pwd)"
ROOTW="$(pwd | sed -E 's#^/([a-zA-Z])/#\1:/#')"   # /d/x → D:/x（MSBuild 只认 Windows 路径）
WIX="$ROOT/installer/tools/wix"
[ -x "$WIX/candle.exe" ] || { echo "缺少 WiX，请先运行 installer/fetch-wix.sh"; exit 1; }
export TMP="$ROOTW/.tmp" TEMP="$ROOTW/.tmp"
mkdir -p "$TMP"
APP="$ROOT/desktop/YouypSniper/bin/Release/app"
STAGE="$ROOTW/installer/staging"

echo "[1/5] 构建程序"
powershell -NoProfile -Command "Get-Process uuyp-sniper -ErrorAction SilentlyContinue | Stop-Process -Force" 2>/dev/null || true
(cd desktop/YouypSniper && dotnet build -c Release -o bin/Release/app | grep -E "error|已成功" | head -3)

echo "[2/5] 组装 staging"
mkdir -p "$STAGE/data"
cp -f "$APP"/uuyp-sniper.exe "$APP"/uuyp-sniper.dll "$APP"/uuyp-sniper.deps.json \
      "$APP"/uuyp-sniper.runtimeconfig.json "$APP"/Wpf.Ui.dll "$APP"/Wpf.Ui.Abstractions.dll "$STAGE"/
cp -f "$ROOT/data/catalog.json" "$STAGE/data/"
cp -f "$ROOT/config.example.json" "$STAGE/config.json"

echo "[3/5] 采集文件清单"
"$WIX/heat.exe" dir "$STAGE" -cg AppFiles -dr INSTALLFOLDER -gg -g1 -sfrag -sreg -scom -ke -srd \
  -var var.StagingDir -out "$ROOT/installer/files.wxs" > /dev/null

echo "[4/5] 编译"
cd "$ROOT/installer"
rm -f ./*.wixobj youyp-sniper.msi
"$WIX/candle.exe" -nologo -ext WixUIExtension -ext WixUtilExtension -dStagingDir="$STAGE" product.wxs files.wxs

echo "[5/5] 链接（-sval：跳过 ICE 校验，沙箱/CI 无安装服务时需要）"
"$WIX/light.exe" -nologo -sval -ext WixUIExtension -ext WixUtilExtension -loc zh-CN.wxl -cultures:zh-CN \
  product.wixobj files.wixobj -o youyp-sniper.msi
mkdir -p "$ROOT/dist"
cp -f youyp-sniper.msi "$ROOT/dist/youyp-sniper-1.0.10.msi"
ls -lh "$ROOT/dist/youyp-sniper-1.0.10.msi"
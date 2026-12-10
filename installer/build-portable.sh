#!/usr/bin/env bash
# 产出便携版 zip：解压即可运行，不含任何安装脚本
set -euo pipefail
cd "$(dirname "$0")/.."
ROOT="$(pwd)"
ROOTW="$(pwd | sed -E 's#^/([a-zA-Z])/#\1:/#')"
export TMP="$ROOTW/.tmp" TEMP="$ROOTW/.tmp"; mkdir -p "$TMP"
APP="$ROOT/desktop/YouypSniper/bin/Release/app"
STAGE="$ROOT/dist/portable-src"
VER="1.0.8"

echo "[1/3] 构建程序"
(cd desktop/YouypSniper && dotnet build -c Release -o bin/Release/app | grep -E "error|已成功" | head -2)

echo "[2/3] 组装"
rm -rf "$STAGE"; mkdir -p "$STAGE/data"
cp -f "$APP"/uuyp-sniper.exe "$APP"/uuyp-sniper.dll "$APP"/uuyp-sniper.deps.json \
      "$APP"/uuyp-sniper.runtimeconfig.json "$APP"/Wpf.Ui.dll "$APP"/Wpf.Ui.Abstractions.dll "$STAGE"/
cp -f "$ROOT/data/catalog.json" "$STAGE/data/catalog.json"
cp -f "$ROOT/config.example.json" "$STAGE/config.json"

echo "[3/3] 打包"
rm -f "$ROOT/dist/youyp-sniper-$VER.zip"
powershell -NoProfile -Command "Compress-Archive -Path \"$ROOTW/dist/portable-src/*\" -DestinationPath \"$ROOTW/dist/youyp-sniper-$VER.zip\" -Force" >/dev/null
ls -l --time-style=+%H:%M:%S "$ROOT/dist/youyp-sniper-$VER.zip"

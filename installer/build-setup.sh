#!/usr/bin/env bash
# 构建不依赖 Windows Installer 的 setup.exe（IExpress 自解压包）
set -euo pipefail
cd "$(dirname "$0")/.."
ROOT="$(pwd)"
ROOTW="$(pwd | sed -E 's#^/([a-zA-Z])/#\1:/#')"
export TMP="$ROOTW/.tmp" TEMP="$ROOTW/.tmp"; mkdir -p "$TMP"
APP="$ROOT/desktop/YouypSniper/bin/Release/app"
STAGE="$ROOT/dist/setup-src"
VER="1.0.6"

echo "[1/4] 构建程序"
powershell -NoProfile -Command "Get-Process uuyp-sniper -ErrorAction SilentlyContinue | Stop-Process -Force" 2>/dev/null || true
(cd desktop/YouypSniper && dotnet build -c Release -o bin/Release/app | grep -E "error|已成功" | head -2)

echo "[2/4] 组装"
rm -rf "$STAGE"; mkdir -p "$STAGE"
cp -f "$APP"/uuyp-sniper.exe "$APP"/uuyp-sniper.dll "$APP"/uuyp-sniper.deps.json \
      "$APP"/uuyp-sniper.runtimeconfig.json "$APP"/Wpf.Ui.dll "$APP"/Wpf.Ui.Abstractions.dll "$STAGE"/
cp -f "$ROOT/data/catalog.json" "$STAGE/catalog.json"
cp -f "$ROOT/config.example.json" "$STAGE/config.json"
cp -f "$ROOT/installer/portable/install.bat" "$ROOT/installer/portable/uninstall.bat" \
      "$ROOT/installer/portable/mkshortcut.ps1" "$STAGE"/

echo "[3/4] 生成 SED"
SED="$ROOT/dist/setup.sed"
{
  printf '[Version]\r\nClass=IEXPRESS\r\nSEDVersion=3\r\n[Options]\r\n'
  printf 'PackagePurpose=InstallApp\r\nShowInstallProgramWindow=1\r\nHideExtractAnimation=0\r\n'
  printf 'UseLongFileName=1\r\nInsideCompressed=1\r\nCAB_FixedSize=0\r\nCAB_ResvCodeSigning=0\r\n'
  printf 'RebootMode=N\r\nInstallPrompt=\r\nDisplayLicense=\r\nFinishMessage=\r\n'
  printf 'TargetName=%s\\dist\\youyp-sniper-%s-setup.exe\r\n' "$ROOTW" "$VER"
  printf 'FriendlyName=YouypSniper Setup\r\nAppLaunched=install.bat\r\nPostInstallCmd=<None>\r\n'
  printf 'AdminQuietInstCmd=install.bat\r\nUserQuietInstCmd=install.bat\r\nSourceFiles=SourceFiles\r\n'
  printf '[Strings]\r\n'
  i=0
  for f in uuyp-sniper.exe uuyp-sniper.dll uuyp-sniper.deps.json uuyp-sniper.runtimeconfig.json \
           Wpf.Ui.dll Wpf.Ui.Abstractions.dll config.json catalog.json install.bat uninstall.bat mkshortcut.ps1; do
    printf 'FILE%d="%s"\r\n' "$i" "$f"; i=$((i+1))
  done
  printf '[SourceFiles]\r\nSourceFiles0=%s\\dist\\setup-src\r\n[SourceFiles0]\r\n' "$ROOTW"
  for j in $(seq 0 $((i-1))); do printf '%%FILE%d%%=\r\n' "$j"; done
} > "$SED"

echo "[4/4] 打包 setup.exe"
rm -f "$ROOT/dist/youyp-sniper-$VER-setup.exe"
if [ -x /c/Windows/System32/iexpress.exe ]; then IEP=/c/Windows/System32/iexpress.exe; else IEP=iexpress; fi
"$IEP" /N "$SED"
ls -l --time-style=+%H:%M:%S "$ROOT/dist/youyp-sniper-$VER-setup.exe"

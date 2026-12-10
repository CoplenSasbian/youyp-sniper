#!/usr/bin/env bash
# 下载 WiX 3.11 绿色版（candle/light/heat）到 installer/tools/wix
set -euo pipefail
cd "$(dirname "$0")"
DEST="tools/wix"
if [ -x "$DEST/candle.exe" ]; then echo "已存在：$DEST"; exit 0; fi
mkdir -p tools
URL="https://github.com/wixtoolset/wix3/releases/download/wix3112rtm/wix311-binaries.zip"
echo "下载 $URL"
curl -L --fail --retry 2 -o tools/wix.zip "$URL"
python -c "import zipfile;zipfile.ZipFile('tools/wix.zip').extractall('$DEST')" 2>/dev/null \
  || unzip -q tools/wix.zip -d "$DEST"
rm -f tools/wix.zip
echo "已解压到 $DEST"

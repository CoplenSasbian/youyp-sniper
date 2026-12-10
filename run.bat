@echo off
chcp 65001 >nul
set EXE=%~dp0desktop\YouypSniper\bin\Release\app\uuyp-sniper.exe
if not exist "%EXE%" (
  echo 未找到程序，请先构建：
  echo   cd desktop\YouypSniper
  echo   dotnet build -c Release -o bin\Release\app
  pause
  exit /b 1
)
start "" "%EXE%"

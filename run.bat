@echo off
chcp 65001 >nul
set EXE=%~dp0desktop\YouypSniper\bin\Release\net10.0\win-x64\uuyp-sniper.exe
if not exist "%EXE%" set EXE=%~dp0desktop\YouypSniper\bin\Release\net10.0\uuyp-sniper.exe
if not exist "%EXE%" (
  echo 未找到程序，请先构建：
  echo   dotnet build desktop\YouypSniper -c Release
  pause
  exit /b 1
)
start "" "%EXE%"
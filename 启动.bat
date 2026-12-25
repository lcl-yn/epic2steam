@echo off
cd /d "%~dp0"
if exist "%~dp0publish\Epic2Steam.exe" (
  start "" "%~dp0publish\Epic2Steam.exe"
) else (
  start "" "%~dp0bin\Release\net8.0-windows\Epic2Steam.exe"
)

@echo off
title CS2 Mirage - Xbox One APPX/MSIX Auto Builder
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0build_xbox_appx.ps1"
echo.
pause

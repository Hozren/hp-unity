@echo off
cd /d "%~dp0"
start "" "%~dp0Campaign.exe" --faculty-room --game-data "%~dp0..\..\GameData" -screen-fullscreen 0 -screen-width 1440 -screen-height 900

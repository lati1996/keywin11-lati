@echo off
if exist "C:\Program Files\KeyWin11Lati\KeyWin11Lati.exe" (
    start "" "C:\Program Files\KeyWin11Lati\KeyWin11Lati.exe"
) else (
    start "" "%~dp0src\KeyWin11Lati\bin\Release\net8.0-windows\KeyWin11Lati.exe"
)

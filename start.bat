@echo off
cd /d "%~dp0"
dotnet run --urls http://localhost:5180
pause

@echo off
setlocal
cd /d "%~dp0"

dotnet build ISG-Doctor.sln -c Release
exit /b %ERRORLEVEL%

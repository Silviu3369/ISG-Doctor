@echo off
cd /d "%~dp0"
echo ===== ISG-Doctor build %DATE% %TIME% ===== > build-log.txt
echo. >> build-log.txt
echo --- dotnet location --- >> build-log.txt
where dotnet >> build-log.txt 2>&1
echo. >> build-log.txt
echo --- dotnet --version --- >> build-log.txt
dotnet --version >> build-log.txt 2>&1
echo. >> build-log.txt
echo --- dotnet build --- >> build-log.txt
dotnet build ISG-Doctor.sln -c Debug >> build-log.txt 2>&1
echo. >> build-log.txt
echo EXITCODE=%ERRORLEVEL% >> build-log.txt

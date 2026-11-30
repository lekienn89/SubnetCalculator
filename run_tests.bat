@echo off
cd /d "%~dp0tests\SubnetCalculator.Tests"
echo Dang chay kiem thu... > "%~dp0test_log.txt"
dotnet test --nologo -v minimal >> "%~dp0test_log.txt" 2>&1
echo EXITCODE=%ERRORLEVEL% >> "%~dp0test_log.txt"
echo Hoan tat. Xem test_log.txt
timeout /t 5 >nul

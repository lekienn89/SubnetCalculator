@echo off
cd /d "%~dp0"
REM Dong ban dang chay (neu co) de khong bi khoa file .exe khi build
taskkill /f /im SubnetCalculator.exe >nul 2>&1
echo Dang build, vui long doi... > build_log.txt
dotnet --list-sdks >> build_log.txt 2>&1

REM 1) Ban 1 file .exe (tien, nhung tu giai nen thu vien native vao %%TEMP%% khi chay)
dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o publish >> build_log.txt 2>&1
echo EXITCODE_SINGLEFILE=%ERRORLEVEL% >> build_log.txt

REM 2) Ban thu muc (khong giai nen vao %%TEMP%% - phu hop may co AppLocker/EDR chat)
dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=false -o publish-folder >> build_log.txt 2>&1
echo EXITCODE_FOLDER=%ERRORLEVEL% >> build_log.txt

REM 3) Ma bam SHA-256 de doi chieu tinh toan ven khi phan phoi
certutil -hashfile publish\SubnetCalculator.exe SHA256 > publish\SubnetCalculator.exe.sha256.txt 2>&1
type publish\SubnetCalculator.exe.sha256.txt >> build_log.txt

echo EXITCODE=%ERRORLEVEL% >> build_log.txt
echo Hoan tat. Xem build_log.txt
timeout /t 5 >nul

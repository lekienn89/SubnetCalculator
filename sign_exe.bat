@echo off
REM Ky so (Authenticode) cho SubnetCalculator.exe bang chung thu so cua co quan.
REM Cach dung:  sign_exe.bat <THUMBPRINT_CHUNG_THU>
REM Can Windows SDK (signtool.exe) va chung thu Code Signing nam trong kho chung thu cua may.
REM Mang noi bo khong ra Internet: bo tham so /tr /td (hoac dung may chu timestamp noi bo).
if "%~1"=="" (
  echo Cach dung: sign_exe.bat ^<thumbprint^>
  exit /b 1
)
cd /d "%~dp0"
signtool sign /sha1 %1 /fd SHA256 /tr http://timestamp.digicert.com /td SHA256 publish\SubnetCalculator.exe
signtool verify /pa publish\SubnetCalculator.exe

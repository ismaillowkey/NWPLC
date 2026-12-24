@echo off
setlocal enabledelayedexpansion
pushd "%~dp0"

where dotnet >nul 2>&1
if errorlevel 1 goto :err_no_dotnet

:menu
cls
echo ============================================================
echo   NWPLC Testing Read/Write Runner (exampleTest)
echo ============================================================
echo.
echo   Pilih file testing yang ingin dijalankan:
echo.

set "COUNT=0"
for %%F in ("*.cs") do (
    set /a COUNT+=1
    set "FILE_!COUNT!=%%~fF"
    set "NAME_!COUNT!=%%~nxF"
    echo     [!COUNT!] %%~nxF
)

if "!COUNT!"=="0" goto :err_no_files

echo     [0] Keluar
echo.
set "CHOICE="
set /p "CHOICE=Masukkan pilihan (0-!COUNT!): "

if not defined CHOICE goto :invalid_choice
set "CHOICE=!CHOICE:"=!"
if not defined CHOICE goto :invalid_choice
if "!CHOICE!"=="0" goto :end_exit

set "IDX=0"
:find_choice
set /a IDX+=1
if !IDX! gtr !COUNT! goto :invalid_choice
if "!CHOICE!"=="!IDX!" goto :run_choice
goto :find_choice

:run_choice
for %%K in (!IDX!) do (
    set "TARGET_FILE=!FILE_%%K!"
    set "TARGET_NAME=!NAME_%%K!"
)

echo.
echo ------------------------------------------------------------
echo   Menjalankan: !TARGET_NAME!
echo ------------------------------------------------------------
echo.

dotnet run "!TARGET_FILE!"
set "RUN_EXIT=!ERRORLEVEL!"

echo.
echo ------------------------------------------------------------
if not "!RUN_EXIT!"=="0" goto :run_failed
set "PRINT_MSG=  [HASIL] !TARGET_NAME! SELESAI - Semua data SAMA (Exit Code: 0)"
call :print_green
echo ------------------------------------------------------------
echo.
pause
goto :menu

:run_failed
set "PRINT_MSG=  [HASIL] !TARGET_NAME! GAGAL / ADA PERBEDAAN (Exit Code: !RUN_EXIT!)"
call :print_red
set "PRINT_MSG=  Periksa detail output di atas."
call :print_red
echo ------------------------------------------------------------
echo.
pause
goto :menu

:invalid_choice
echo.
set "PRINT_MSG=[ERROR] Pilihan '!CHOICE!' tidak valid. Pilih angka 0 sampai !COUNT!."
call :print_red
echo.
pause
goto :menu

:err_no_files
echo.
set "PRINT_MSG=[ERROR] Tidak ada file *.cs di dalam folder: %CD%"
call :print_red
echo.
pause
popd
exit /b 1

:err_no_dotnet
echo.
set "PRINT_MSG=[ERROR] Perintah 'dotnet' tidak ditemukan di PATH."
call :print_red
echo Pastikan .NET SDK sudah terinstall.
echo.
pause
popd
exit /b 1

:print_green
powershell -NoProfile -Command "Write-Host $env:PRINT_MSG -ForegroundColor Green"
if errorlevel 1 echo !PRINT_MSG!
goto :eof

:print_red
powershell -NoProfile -Command "Write-Host $env:PRINT_MSG -ForegroundColor Red"
if errorlevel 1 echo !PRINT_MSG!
goto :eof

:end_exit
popd
exit /b 0

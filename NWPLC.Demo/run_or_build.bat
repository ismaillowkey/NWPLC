@echo off
setlocal
title NWPLC.Demo - WinForms Test Tool Runner

:: Pindah ke direktori tempat script ini berada
cd /d "%~dp0"

echo ==========================================================
echo   NWPLC.Demo - Unified PLC Communication Test Tool
echo   Target Framework: .NET Framework 4.7.2
echo ==========================================================
echo.

set "CSPROJ_PATH=NWPLC.Demo.csproj"
set "EXE_RELEASE=bin\Release\net472\NWPLC.Demo.exe"
set "EXE_PATH=%EXE_RELEASE%"

:: Pastikan file project tersedia
if not exist "%CSPROJ_PATH%" goto CSPROJ_NOT_FOUND

echo [INFO] Melakukan build proyek %CSPROJ_PATH% (Release) sebelum menjalankan aplikasi...
echo.

dotnet build "%CSPROJ_PATH%" -c Release
if %ERRORLEVEL% neq 0 goto BUILD_ERROR

set "EXE_PATH=%EXE_RELEASE%"
if not exist "%EXE_PATH%" goto FILE_NOT_FOUND

:RUN_APP
echo.
echo [INFO] Menjalankan aplikasi NWPLC.Demo...
echo [INFO] Path: %EXE_PATH%
echo.

start "" "%EXE_PATH%"
if %ERRORLEVEL% neq 0 goto LAUNCH_ERROR

echo [OK] Aplikasi NWPLC.Demo berhasil dijalankan.
echo.
pause
exit /b 0

:CSPROJ_NOT_FOUND
echo.
echo ==========================================================
echo [ERROR] File proyek tidak ditemukan:
echo %CSPROJ_PATH%
echo ==========================================================
echo Pastikan script ini dijalankan dari dalam folder NWPLC.Demo.
echo.
pause
exit /b 1

:BUILD_ERROR
echo.
echo ==========================================================
echo [ERROR] Proses build gagal dengan kode error: %ERRORLEVEL%
echo ==========================================================
echo Silakan periksa pesan error kompilasi di atas.
echo.
pause
exit /b 1

:FILE_NOT_FOUND
echo.
echo ==========================================================
echo [ERROR] File executable tidak ditemukan setelah proses build:
echo %EXE_PATH%
echo ==========================================================
echo.
pause
exit /b 1

:LAUNCH_ERROR
echo.
echo ==========================================================
echo [ERROR] Gagal menjalankan aplikasi executable!
echo Kode error: %ERRORLEVEL%
echo ==========================================================
echo.
pause
exit /b 1

@echo off
setlocal
title NWPLC.Demo - WinForms Test Tool Runner

:: Change to the directory containing this script
cd /d "%~dp0"

echo ==========================================================
echo   NWPLC.Demo - Unified PLC Communication Test Tool
echo   Target Framework: .NET Framework 4.7.2
echo ==========================================================
echo.

set "CSPROJ_PATH=NWPLC.Demo.csproj"
set "EXE_RELEASE=bin\Release\net472\NWPLC.Demo.exe"
set "EXE_PATH=%EXE_RELEASE%"

:: Verify that the project file exists
if not exist "%CSPROJ_PATH%" goto CSPROJ_NOT_FOUND

echo [INFO] Building project %CSPROJ_PATH% (Release) before launching the application...
echo.

dotnet build "%CSPROJ_PATH%" -c Release
set "BUILD_EXIT=%ERRORLEVEL%"
if not "%BUILD_EXIT%"=="0" goto BUILD_ERROR

set "EXE_PATH=%EXE_RELEASE%"
if not exist "%EXE_PATH%" goto FILE_NOT_FOUND

:RUN_APP
echo.
echo [INFO] Launching application NWPLC.Demo...
echo [INFO] Path: %EXE_PATH%
echo.

"%EXE_PATH%"
set "APP_EXIT=%ERRORLEVEL%"
if not "%APP_EXIT%"=="0" goto LAUNCH_ERROR

echo [OK] The NWPLC.Demo application has closed successfully.
echo.
echo Press any key to continue . . .
pause >nul
exit /b 0

:CSPROJ_NOT_FOUND
echo.
echo ==========================================================
echo [ERROR] Project file not found:
echo %CSPROJ_PATH%
echo ==========================================================
echo Make sure this script is located in the NWPLC.Demo folder.
echo.
echo Press any key to continue . . .
pause >nul
exit /b 1

:BUILD_ERROR
echo.
echo ==========================================================
echo [ERROR] Build failed with exit code: %BUILD_EXIT%
echo ==========================================================
echo Please review the build errors above.
echo.
echo Press any key to continue . . .
pause >nul
exit /b 1

:FILE_NOT_FOUND
echo.
echo ==========================================================
echo [ERROR] Executable file not found after building:
echo %EXE_PATH%
echo ==========================================================
echo.
echo Press any key to continue . . .
pause >nul
exit /b 1

:LAUNCH_ERROR
echo.
echo ==========================================================
echo [ERROR] The application could not start or exited with an error.
echo Exit code: %APP_EXIT%
echo ==========================================================
echo.
echo Press any key to continue . . .
pause >nul
exit /b 1

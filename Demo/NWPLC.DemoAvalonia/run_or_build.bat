@echo off
setlocal
title NWPLC.DemoAvalonia - Avalonia Test Tool Runner

:: Change to the directory containing this script.
cd /d "%~dp0"
if errorlevel 1 goto DIRECTORY_ERROR

echo ==========================================================
echo   NWPLC.DemoAvalonia - Unified PLC Communication Test Tool
echo   Target Framework: .NET 10.0
echo ==========================================================
echo.

set "CSPROJ_PATH=NWPLC.DemoAvalonia.csproj"
set "EXE_PATH=bin\Release\net10.0\NWPLC.DemoAvalonia.exe"

if not exist "%CSPROJ_PATH%" goto CSPROJ_NOT_FOUND
where dotnet >nul 2>&1
if errorlevel 1 goto DOTNET_NOT_FOUND

echo [INFO] Building project %CSPROJ_PATH% (Release) before launching the application...
echo.
dotnet build "%CSPROJ_PATH%" -c Release
set "BUILD_EXIT=%ERRORLEVEL%"
if not "%BUILD_EXIT%"=="0" goto BUILD_ERROR
if not exist "%EXE_PATH%" goto FILE_NOT_FOUND

echo.
echo [INFO] Launching application NWPLC.DemoAvalonia...
echo [INFO] Path: %EXE_PATH%
echo [INFO] This terminal will wait until the application closes.
echo.
:: Run directly in this terminal without a hidden background process.
"%EXE_PATH%"
set "APP_EXIT=%ERRORLEVEL%"
if not "%APP_EXIT%"=="0" goto LAUNCH_ERROR

echo.
echo [OK] The NWPLC.DemoAvalonia application has closed successfully.
echo.
echo Press any key to continue . . .
pause >nul
exit /b 0

:DIRECTORY_ERROR
echo.
echo [ERROR] Could not open the script directory:
echo "%~dp0"
echo.
echo Press any key to continue . . .
pause >nul
exit /b 1

:CSPROJ_NOT_FOUND
echo.
echo [ERROR] Project file not found:
echo "%CSPROJ_PATH%"
echo Make sure this script is located in the NWPLC.DemoAvalonia folder.
echo.
echo Press any key to continue . . .
pause >nul
exit /b 1

:DOTNET_NOT_FOUND
echo.
echo [ERROR] The dotnet command was not found in PATH.
echo Make sure .NET SDK 10.0 or a compatible SDK is installed.
echo.
echo Press any key to continue . . .
pause >nul
exit /b 1

:BUILD_ERROR
echo.
echo [ERROR] Build failed with exit code: %BUILD_EXIT%
echo Please review the build errors above.
echo.
echo Press any key to continue . . .
pause >nul
exit /b 1

:FILE_NOT_FOUND
echo.
echo [ERROR] Executable file not found after building:
echo "%EXE_PATH%"
echo.
echo Press any key to continue . . .
pause >nul
exit /b 1

:LAUNCH_ERROR
echo.
echo [ERROR] The application could not start or exited with an error.
echo Exit code: %APP_EXIT%
echo.
echo Press any key to continue . . .
pause >nul
exit /b 1
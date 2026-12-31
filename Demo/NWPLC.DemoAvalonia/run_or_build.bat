@echo off
setlocal
title NWPLC.DemoAvalonia - Avalonia Test Tool Runner

:: Change to the directory containing this script.
cd /d "%~dp0"
if errorlevel 1 goto DIRECTORY_ERROR

set "CSPROJ_PATH=NWPLC.DemoAvalonia.csproj"
set "EXE_PATH=bin\Release\net10.0\NWPLC.DemoAvalonia.exe"
set "PORTABLE_DIR=output\NWPLC.DemoAvalonia"
set "PORTABLE_EXE=%PORTABLE_DIR%\NWPLC.DemoAvalonia.exe"

if not exist "%CSPROJ_PATH%" goto CSPROJ_NOT_FOUND
where dotnet >nul 2>&1
if errorlevel 1 goto DOTNET_NOT_FOUND

:MENU
cls
echo ==========================================================
echo   NWPLC.DemoAvalonia - Unified PLC Communication Test Tool
echo   Target Framework: .NET 10.0
echo ==========================================================
echo.
echo   1. Run
echo   2. Build portable
echo.
choice /c 12 /n /m "Select option [1-2]: "
if errorlevel 255 goto INVALID_CHOICE
if errorlevel 2 goto BUILD_PORTABLE
if errorlevel 1 goto RUN_MODE
goto INVALID_CHOICE

:INVALID_CHOICE
echo.
echo [ERROR] Invalid selection. Please press 1 or 2.
echo.
echo Press any key to return to the menu . . .
pause >nul
goto MENU

:RUN_MODE
echo.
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

:BUILD_PORTABLE
echo.
echo [INFO] Building portable package (framework-dependent, no .NET runtime)...
echo [INFO] Output folder: %PORTABLE_DIR%
echo.

if exist "%PORTABLE_DIR%" rmdir /s /q "%PORTABLE_DIR%"
if exist "%PORTABLE_DIR%" goto CLEAN_ERROR

dotnet publish "%CSPROJ_PATH%" -c Release --self-contained false -o "%PORTABLE_DIR%"
set "PUBLISH_EXIT=%ERRORLEVEL%"
if not "%PUBLISH_EXIT%"=="0" goto PUBLISH_ERROR

if not exist "%PORTABLE_EXE%" goto PORTABLE_EXE_NOT_FOUND

echo.
echo ==========================================================
echo [OK] Portable build completed successfully.
echo Output folder: %cd%\%PORTABLE_DIR%
echo Executable:    %cd%\%PORTABLE_EXE%
echo ==========================================================
echo.
echo Press any key to continue . . .
pause >nul
exit /b 0

:DIRECTORY_ERROR
echo.
echo ==========================================================
echo [ERROR] Could not open the script directory:
echo "%~dp0"
echo ==========================================================
echo.
echo Press any key to continue . . .
pause >nul
exit /b 1

:CSPROJ_NOT_FOUND
echo.
echo ==========================================================
echo [ERROR] Project file not found:
echo "%CSPROJ_PATH%"
echo Make sure this script is located in the NWPLC.DemoAvalonia folder.
echo ==========================================================
echo.
echo Press any key to continue . . .
pause >nul
exit /b 1

:DOTNET_NOT_FOUND
echo.
echo ==========================================================
echo [ERROR] The dotnet command was not found in PATH.
echo Make sure .NET SDK 10.0 or a compatible SDK is installed.
echo ==========================================================
echo.
echo Press any key to continue . . .
pause >nul
exit /b 1

:CLEAN_ERROR
echo.
echo ==========================================================
echo [ERROR] Could not remove previous portable folder:
echo %PORTABLE_DIR%
echo Close any running NWPLC.DemoAvalonia.exe from that folder and try again.
echo ==========================================================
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

:PUBLISH_ERROR
echo.
echo ==========================================================
echo [ERROR] Portable build failed with exit code: %PUBLISH_EXIT%
echo ==========================================================
echo Please review the publish errors above.
echo.
echo Press any key to continue . . .
pause >nul
exit /b 1

:FILE_NOT_FOUND
echo.
echo ==========================================================
echo [ERROR] Executable file not found after building:
echo "%EXE_PATH%"
echo ==========================================================
echo.
echo Press any key to continue . . .
pause >nul
exit /b 1

:PORTABLE_EXE_NOT_FOUND
echo.
echo ==========================================================
echo [ERROR] Executable file not found after portable publish:
echo "%PORTABLE_EXE%"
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

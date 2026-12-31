@echo off
setlocal
pushd "%~dp0"

if not exist "src\NWPLC.csproj" goto :err_no_csproj

where dotnet >nul 2>&1
if errorlevel 1 goto :err_no_dotnet

:menu
cls
echo ============================================================
echo   NWPLC Library Publisher (Release DLL / NuGet)
echo ============================================================
echo.
echo   Select an action:
echo.
echo     [1] PUBLISH DLL   - all frameworks to publish\[framework]
echo     [2] CREATE NUPKG  - NuGet package to publish\nuget
echo.
set "CHOICE="
set /p "CHOICE=Enter your choice (1-2): "

if "%CHOICE%"=="1" goto :publish_dll
if "%CHOICE%"=="2" goto :pack_nuget
if not defined CHOICE goto :end_exit

echo.
echo [ERROR] Invalid choice "%CHOICE%". Select 1 or 2.
pause
goto :menu

:publish_dll
echo.
echo ------------------------------------------------------------
echo   Publishing NWPLC DLL for all target frameworks (Release)
echo   Output: %CD%\publish\[framework]
echo ------------------------------------------------------------
echo.

for %%F in (net47 net472 netstandard2.0 net6.0 net8.0 net10.0) do (
    set "TFM=%%F"
    echo.
    echo [PUBLISH] %%F to publish\%%F
    dotnet publish "src\NWPLC.csproj" -c Release -f %%F -o "publish\%%F"
    if errorlevel 1 goto :err_publish
)

echo.
echo ============================================================
echo   [SUCCESS] All DLLs have been published!
echo   Location: %CD%\publish\[framework]
echo ============================================================
echo.
pause
popd
exit /b 0

:pack_nuget
set "OUT_DIR=publish\nuget"
echo.
echo ------------------------------------------------------------
echo   Packing NWPLC NuGet Package (all target frameworks, Release)
echo   Output: %CD%\%OUT_DIR%
echo ------------------------------------------------------------
echo.

if not exist "%OUT_DIR%" mkdir "%OUT_DIR%"

dotnet pack "src\NWPLC.csproj" -c Release -o "%OUT_DIR%"
if errorlevel 1 goto :err_pack

echo.
echo ============================================================
echo   [SUCCESS] NuGet package created!
echo   .nupkg file location: %CD%\%OUT_DIR%
echo ============================================================
echo.
dir /b "%OUT_DIR%\*.nupkg"
echo.
pause
popd
exit /b 0

:err_pack
echo.
echo ============================================================
echo   [ERROR] NuGet package creation failed!
echo   Review the error messages above.
echo ============================================================
echo.
pause
popd
exit /b 1

:err_no_csproj
echo.
echo [ERROR] File "src\NWPLC.csproj" was not found in: %CD%
echo Make sure publish.bat is in the NWPLC root directory.
echo.
pause
popd
exit /b 1

:err_no_dotnet
echo.
echo [ERROR] Command "dotnet" was not found in PATH.
echo Make sure the .NET SDK is installed.
echo.
pause
popd
exit /b 1

:err_publish
echo.
echo ============================================================
echo   [ERROR] Publishing framework %TFM% failed!
echo   Review the error messages above.
echo ============================================================
echo.
pause
popd
exit /b 1

:end_exit
pause
popd
exit /b 0

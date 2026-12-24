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
echo   Pilih tindakan:
echo.
echo     [1] PUBLISH DLL   - semua framework ke publish\[framework]
echo     [2] CREATE NUPKG  - paket NuGet ke publish\nuget
echo.
set "CHOICE="
set /p "CHOICE=Masukkan pilihan (1-2): "

if "%CHOICE%"=="1" goto :publish_dll
if "%CHOICE%"=="2" goto :pack_nuget
if not defined CHOICE goto :end_exit

echo.
echo [ERROR] Pilihan "%CHOICE%" tidak valid. Pilih 1 atau 2.
pause
goto :menu

:publish_dll
echo.
echo ------------------------------------------------------------
echo   Publishing NWPLC DLL untuk semua target framework (Release)
echo   Output: %CD%\publish\[framework]
echo ------------------------------------------------------------
echo.

for %%F in (net47 net472 netstandard2.0 net6.0 net8.0 net10.0) do (
    set "TFM=%%F"
    echo.
    echo [PUBLISH] %%F ke publish\%%F
    dotnet publish "src\NWPLC.csproj" -c Release -f %%F -o "publish\%%F"
    if errorlevel 1 goto :err_publish
)

echo.
echo ============================================================
echo   [SUKSES] Semua DLL selesai di-publish!
echo   Lokasi: %CD%\publish\[framework]
echo ============================================================
echo.
pause
popd
exit /b 0

:pack_nuget
set "OUT_DIR=publish\nuget"
echo.
echo ------------------------------------------------------------
echo   Packing NWPLC NuGet Package (semua TFM, Release)
echo   Output: %CD%\%OUT_DIR%
echo ------------------------------------------------------------
echo.

if not exist "%OUT_DIR%" mkdir "%OUT_DIR%"

dotnet pack "src\NWPLC.csproj" -c Release -o "%OUT_DIR%"
if errorlevel 1 goto :err_pack

echo.
echo ============================================================
echo   [SUKSES] NuGet package dibuat!
echo   Lokasi file .nupkg: %CD%\%OUT_DIR%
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
echo   [ERROR] Pack NuGet gagal!
echo   Periksa pesan error di atas.
echo ============================================================
echo.
pause
popd
exit /b 1

:err_no_csproj
echo.
echo [ERROR] File "src\NWPLC.csproj" tidak ditemukan di folder: %CD%
echo Pastikan publish.bat berada di folder root NWPLC.
echo.
pause
popd
exit /b 1

:err_no_dotnet
echo.
echo [ERROR] Perintah "dotnet" tidak ditemukan di PATH.
echo Pastikan .NET SDK sudah terinstall.
echo.
pause
popd
exit /b 1

:err_publish
echo.
echo ============================================================
echo   [ERROR] Publish untuk framework %TFM% gagal!
echo   Periksa pesan error di atas.
echo ============================================================
echo.
pause
popd
exit /b 1

:end_exit
popd
exit /b 0

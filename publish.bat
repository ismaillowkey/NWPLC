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
echo   Pilih Target Framework yang akan di-publish:
echo.
echo     [1] net47
echo     [2] net472
echo     [3] netstandard2.0
echo     [4] net6.0
echo     [5] net8.0
echo     [6] net10.0
echo.
echo     [7] NuGet Package (.nupkg, semua TFM sekaligus)
echo.
echo     [0] Keluar
echo.
set "CHOICE="
set /p "CHOICE=Masukkan pilihan (0-7): "

if "%CHOICE%"=="1" goto :pub_net47
if "%CHOICE%"=="2" goto :pub_net472
if "%CHOICE%"=="3" goto :pub_netstandard20
if "%CHOICE%"=="4" goto :pub_net60
if "%CHOICE%"=="5" goto :pub_net80
if "%CHOICE%"=="6" goto :pub_net100
if "%CHOICE%"=="7" goto :pack_nuget
if "%CHOICE%"=="0" goto :end_exit

echo.
echo [ERROR] Pilihan "%CHOICE%" tidak valid. Silakan pilih angka 0 sampai 7.
pause
goto :menu

:pub_net47
set "TFM=net47"
goto :do_publish

:pub_net472
set "TFM=net472"
goto :do_publish

:pub_netstandard20
set "TFM=netstandard2.0"
goto :do_publish

:pub_net60
set "TFM=net6.0"
goto :do_publish

:pub_net80
set "TFM=net8.0"
goto :do_publish

:pub_net100
set "TFM=net10.0"
goto :do_publish

:do_publish
set "OUT_DIR=publish\%TFM%"
echo.
echo ------------------------------------------------------------
echo   Publishing NWPLC [%TFM%] (Release)
echo   Output: %CD%\%OUT_DIR%
echo ------------------------------------------------------------
echo.

dotnet publish "src\NWPLC.csproj" -c Release -f "%TFM%" -o "%OUT_DIR%"
if errorlevel 1 goto :err_publish

echo.
echo ============================================================
echo   [SUKSES] Publish selesai!
echo   Lokasi file DLL: %CD%\%OUT_DIR%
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

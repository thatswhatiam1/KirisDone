@echo off
setlocal enabledelayedexpansion
title Kiris Donati DONE - ETABS plugin kurulumu

set "ROOT=%~dp0"
set "DEST=C:\ETABSPlugins\KirisDone"

echo.
echo  ============================================================
echo    Kiris Donati DONE  -  ETABS plugin derleme ve kurulum
echo  ============================================================
echo.

REM ------------------------------------------------------------------
REM  1) .NET 8 SDK
REM ------------------------------------------------------------------
where dotnet >nul 2>&1
if errorlevel 1 goto NO_DOTNET

dotnet --list-sdks 2>nul | findstr /b /c:"8." >nul
if errorlevel 1 goto NO_SDK8
echo  [1/5] .NET 8 SDK bulundu.

REM ------------------------------------------------------------------
REM  2) ETABS klasoru
REM
REM     DIKKAT: "Computers and Structures" altinda SAP2000, SAFE ve
REM     CSiBridge de CSiAPIv1.dll icerir. Bu yuzden SADECE "ETABS" ile
REM     baslayan klasorlere bakiyoruz - yoksa yanlis programi seceriz.
REM ------------------------------------------------------------------
set "ETABS=%~1"
if not "%ETABS%"=="" goto CHECK_ETABS

set "FOUND=0"
for %%B in ("C:\Program Files\Computers and Structures" "C:\Program Files (x86)\Computers and Structures") do (
  if exist "%%~B" (
    for /d %%D in ("%%~B\ETABS*") do (
      if exist "%%D\CSiAPIv1.dll" (
        set /a FOUND+=1
        set "ETABS=%%D"
        echo        aday: %%D
      )
    )
  )
)

if %FOUND% GTR 1 (
  echo.
  echo        Birden fazla ETABS bulundu, en yenisi secildi.
  echo        Baskasini kullanmak icin:  KUR.cmd "C:\Program Files\Computers and Structures\ETABS 22"
  echo.
)

:CHECK_ETABS
if "%ETABS%"=="" goto NO_ETABS
if not exist "%ETABS%\CSiAPIv1.dll" goto NO_ETABS

echo %ETABS% | findstr /i /c:"ETABS" >nul
if errorlevel 1 goto NOT_ETABS

echo  [2/5] ETABS secildi: %ETABS%

REM ------------------------------------------------------------------
REM  3) Derle
REM ------------------------------------------------------------------
echo  [3/5] Derleniyor...
echo.
dotnet build "%ROOT%src\KirisDonePlugin\KirisDonePlugin.csproj" -c Release -p:EtabsPath="%ETABS%" -v minimal
if errorlevel 1 goto BUILD_FAIL

REM Derleme ciktisi yerel diskte - bkz. ..\Directory.Build.props
set "OUT=%LOCALAPPDATA%\KirisDone-derleme\KirisDonePlugin\bin\Release\net8.0-windows"
if not exist "%OUT%\KirisDonePlugin.dll" goto NO_OUTPUT

REM ------------------------------------------------------------------
REM  4) Kalici klasore kopyala
REM ------------------------------------------------------------------
if not exist "%DEST%" mkdir "%DEST%" >nul 2>&1
xcopy "%OUT%\*" "%DEST%\" /E /Y /I >nul
if errorlevel 1 goto COPY_FAIL

REM CSiAPIv1.dll bu klasorde OLMAMALI - ETABS zaten yukluyor, ikinci kopya
REM tip cakismasina yol acar ve plugin InvalidCastException ile duser.
if exist "%DEST%\CSiAPIv1.dll" del /q "%DEST%\CSiAPIv1.dll"

echo  [4/5] Kuruldu: %DEST%

REM ------------------------------------------------------------------
REM  5) Bagimsiz exe
REM ------------------------------------------------------------------
dotnet publish "%ROOT%src\KirisDone.App\KirisDone.App.csproj" -c Release -o "%DEST%\..\KirisDoneExe" -v quiet >nul 2>&1
if errorlevel 1 (
  echo  [5/5] Bagimsiz exe derlenemedi ^(plugin yine de kuruldu^).
) else (
  echo  [5/5] Bagimsiz program: C:\ETABSPlugins\KirisDoneExe\KirisDone.exe
)

echo.
echo  ============================================================
echo    SIRADAKI ADIM  -  ETABS icinde:
echo.
echo      1) Tools  ^>  Add/Show Plugins
echo      2) Add dugmesi
echo      3) Su dosyayi secin:
echo         %DEST%\KirisDonePlugin.dll
echo      4) OK  -  plugin artik Tools menusunde gorunur.
echo  ============================================================
echo.
echo  Klasor aciliyor...
start "" "%DEST%"
goto END

REM ==================================================================

:NO_DOTNET
echo  HATA: .NET SDK kurulu degil.
echo.
echo   1) https://dotnet.microsoft.com/download/dotnet/8.0
echo   2) "SDK" sutunundan Windows x64 kurulumunu indirin.
echo      (Runtime degil, SDK olmali. Visual Studio GEREKMEZ.)
echo.
goto END

:NO_SDK8
echo  HATA: .NET 8 SDK bulunamadi. Kurulu SDK surumleri:
echo.
dotnet --list-sdks
echo.
goto END

:NO_ETABS
echo  HATA: ETABS kurulumu bulunamadi.
echo.
echo  Bakilan yer: C:\Program Files\Computers and Structures\ETABS*
echo  (SAP2000, SAFE ve CSiBridge klasorleri bilerek atlanir.)
echo.
echo  ETABS baska bir klasordeyse yolu parametre olarak verin:
echo     KUR.cmd "D:\ETABS 23"
echo.
goto END

:NOT_ETABS
echo  HATA: Verilen klasor bir ETABS kurulumu gibi gorunmuyor:
echo     %ETABS%
echo  Bu plugin ETABS icindir. SAP2000 / SAFE / CSiBridge klasoru vermeyin.
echo.
goto END

:BUILD_FAIL
echo.
echo  HATA: Derleme basarisiz. Yukaridaki hata mesajlarini gonderin.
echo.
goto END

:NO_OUTPUT
echo.
echo  HATA: Derleme bitti ama KirisDonePlugin.dll bulunamadi.
echo  Beklenen yer: %OUT%
echo.
goto END

:COPY_FAIL
echo.
echo  HATA: %DEST% klasorune kopyalanamadi.
echo  KUR.cmd dosyasina sag tiklayip "Yonetici olarak calistir" deneyin.
echo.
goto END

:END
echo.
pause

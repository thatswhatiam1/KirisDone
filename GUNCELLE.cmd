@echo off
setlocal
title KirisDone plugin - guncelle

REM ------------------------------------------------------------------
REM  Yollar betigin KENDI konumundan turetilir (%~dp0).
REM
REM  Klasor adinda Turkce karakter var ("Calismalarim") ve .cmd
REM  dosyalari cmd.exe'nin OEM kod sayfasiyla okunuyor; yol dosyaya duz
REM  metin yazilirsa karakterler bozuluyor ve klasor bulunamiyor.
REM  %~dp0 bu sorunu tamamen ortadan kaldirir.
REM ------------------------------------------------------------------
set "KOK=%~dp0"
REM Derleme ciktisi yerel diskte - bkz. Directory.Build.props
set "KAYNAK=%LOCALAPPDATA%\KirisDone-derleme\KirisDonePlugin\bin\Release\net8.0-windows"
set "PROJE=%KOK%KirisDone-port\src\KirisDonePlugin\KirisDonePlugin.csproj"
set "HEDEF=C:\ETABSPlugins\KirisDone-v5"

echo.
echo  ============================================================
echo    KirisDone ETABS plugin - guncelleme
echo  ============================================================
echo.

REM --- 1) ETABS acikken DLL'ler KILITLIDIR ---------------------------
tasklist /fi "imagename eq ETABS.exe" 2>nul | find /i "ETABS.exe" >nul
if not errorlevel 1 (
  echo  ETABS SU AN ACIK.
  echo.
  echo  Plugin dosyalari ETABS tarafindan kilitleniyor, uzerine yazilamaz.
  echo  Once ETABS'i kapatin, sonra bu betigi tekrar calistirin.
  echo.
  pause
  exit /b 1
)

REM --- 2) HER ZAMAN derle -------------------------------------------
REM
REM  Once "dosya yoksa derle" yaziyordu. Tuzak: kaynak degistiginde bin
REM  klasoru eskide kalmis olabiliyor ve betik ESKI dll'leri kopyaliyordu.
REM  dotnet build zaten guncelse hicbir sey yapmiyor, maliyeti yok.
echo  Derleniyor...
echo.
dotnet build "%PROJE%" -c Release -v minimal
if errorlevel 1 (
  echo.
  echo  HATA: Derleme basarisiz.
  echo.
  pause
  exit /b 1
)

if not exist "%KAYNAK%\KirisDonePlugin.dll" (
  echo  HATA: Derleme sonrasi da bulunamadi:
  echo         %KAYNAK%
  echo.
  pause
  exit /b 1
)

REM --- 3) Kopyala ----------------------------------------------------
if not exist "%HEDEF%" mkdir "%HEDEF%" >nul 2>&1
xcopy "%KAYNAK%\*" "%HEDEF%\" /E /Y /I >nul
if errorlevel 1 (
  echo  HATA: Kopyalanamadi. Bu betigi yonetici olarak calistirmayi deneyin.
  echo.
  pause
  exit /b 1
)

REM CSiAPIv1.dll bu klasorde OLMAMALI - ETABS zaten yukluyor, ikinci
REM kopya tip cakismasina yol acar ve plugin InvalidCastException verir.
if exist "%HEDEF%\CSiAPIv1.dll" del /q "%HEDEF%\CSiAPIv1.dll"

echo  GUNCELLENDI: %HEDEF%
echo.
for %%F in ("%HEDEF%\KirisDonePlugin.dll") do echo    KirisDonePlugin.dll   %%~tF
for %%F in ("%HEDEF%\KirisDone.Etabs.dll") do echo    KirisDone.Etabs.dll   %%~tF
echo.
echo  Simdi ETABS'i acabilirsiniz. Plugin kaydi ayni yeri gosterdigi icin
echo  YENIDEN KAYDETMENIZ GEREKMEZ - Tools menusunden calistirin.
echo.
pause

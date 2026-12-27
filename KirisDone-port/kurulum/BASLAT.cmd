@echo off
setlocal
title KirisDone - baslatiliyor

REM ------------------------------------------------------------------
REM  Paket .NET'i ICINDE tasiyorsa (coreclr.dll exe'nin yaninda) hicbir
REM  sey aranmaz, program dogrudan acilir - internetsiz bilgisayar icin.
REM  Tasimiyorsa .NET 8+ Desktop Runtime aranir; yoksa ne gerektigi duz
REM  Turkce soylenir.
REM
REM  ETABS EKLENTISI bunu GEREKTIRMEZ - o ETABS'in kendi calisma
REM  zamaninda kosar. Bu kontrol yalnizca bagimsiz exe icindir.
REM
REM  Bu dosyanin ICINDE bilerek Turkce karakter YOK (OEM kod sayfasi).
REM ------------------------------------------------------------------
set "KOK=%~dp0"
set "EXE=%KOK%KirisDone.exe"
set "PAYLASILAN=%ProgramFiles%\dotnet\shared\Microsoft.WindowsDesktop.App"

if not exist "%EXE%" goto EXE_YOK

REM --- .NET icinde mi? ---
if exist "%KOK%coreclr.dll" (
  start "" "%EXE%" %*
  exit /b 0
)

REM --- Desktop Runtime 8 / 9 / 10 var mi? ---
if not exist "%PAYLASILAN%" goto RUNTIME_YOK

set "BULUNDU="
for /d %%D in ("%PAYLASILAN%\8.*" "%PAYLASILAN%\9.*" "%PAYLASILAN%\10.*") do set "BULUNDU=%%~nxD"
if "%BULUNDU%"=="" goto RUNTIME_YOK

start "" "%EXE%" %*
exit /b 0

:RUNTIME_YOK
echo.
echo  ============================================================
echo    .NET Desktop Runtime bulunamadi
echo  ============================================================
echo.
echo  Bu paketteki KirisDone.exe .NET 8 (veya daha yeni) DESKTOP
echo  Runtime istiyor. Bu bilgisayarda kurulu gorunmuyor.
echo.
echo  Internet varsa:
echo    https://dotnet.microsoft.com/download/dotnet/8.0
echo    ".NET Desktop Runtime 8.x.x  -  Windows x64" indirilmeli.
echo.
echo  Internet yoksa: paketi hazirlayan bilgisayarda PAKET-YAP.cmd
echo  internete bagliyken calistirilmali - o zaman exe .NET'i icinde
echo  tasir ve burada hicbir sey kurmak gerekmez.
echo.
echo  Not: ETABS EKLENTISI bunu gerektirmez.
echo.
goto SON

:EXE_YOK
echo.
echo  HATA: KirisDone.exe bulunamadi:
echo         %EXE%
echo.
echo  "bagimsiz" klasorunun TAMAMINI kopyaladiginizdan emin olun -
echo  exe yanindaki DLL'lere ihtiyac duyuyor.
echo.

:SON
echo.
pause
exit /b 1

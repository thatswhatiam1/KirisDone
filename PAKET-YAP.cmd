@echo off
setlocal enabledelayedexpansion
title KirisDone - kurulum paketi hazirla

REM ------------------------------------------------------------------
REM  INTERNETSIZ BILGISAYAR icin kurulum paketi uretir.
REM
REM  Cikti (Drive'da, bu dosyanin yaninda):
REM     KirisDone-kurulum-vNN\        klasor
REM     KirisDone-kurulum-vNN.zip     ayni klasor, tek dosya (USB icin)
REM
REM  Paketin icinde:
REM     KUR.cmd      ETABS eklentisini kurar (hedef bilgisayarda cift tik)
REM     eklenti\     ETABS eklentisi
REM     bagimsiz\    KirisDone.exe - KENDI .NET'iyle (hedefte .NET kurmak
REM                  gerekmez; internet yoksa da calisir)
REM
REM  Derleme bu bilgisayarda yapilir (.NET 8 SDK + ETABS gerekir).
REM  Bu dosyanin ICINDE bilerek Turkce karakter YOK (OEM kod sayfasi).
REM ------------------------------------------------------------------
set "KOK=%~dp0"
set "PORT=%KOK%KirisDone-port"
set "SABLON=%PORT%\kurulum"
set "IS=%LOCALAPPDATA%\KirisDone-derleme\paket"

echo.
echo  ============================================================
echo    KirisDone - internetsiz kurulum paketi
echo  ============================================================
echo.

REM --- surum: ProgramSurumu.cs'ten (tek yer) ---
set "SURUM="
for /f "tokens=2 delims==" %%a in ('findstr /c:"string No" "%PORT%\src\KirisDone.Core\ProgramSurumu.cs"') do set "SURUM=%%a"
set "SURUM=%SURUM:"=%"
set "SURUM=%SURUM:;=%"
set "SURUM=%SURUM: =%"
if "%SURUM%"=="" set "SURUM=vYENI"
set "AD=KirisDone-kurulum-%SURUM%"
echo  Surum: %SURUM%

REM --- 1) .NET SDK ---
where dotnet >nul 2>&1
if errorlevel 1 goto SDK_YOK

REM --- 2) ETABS (yalniz derleme referansi icin) ---
set "ETABS="
for %%B in ("C:\Program Files\Computers and Structures" "C:\Program Files (x86)\Computers and Structures") do (
  if exist "%%~B" (
    for /d %%D in ("%%~B\ETABS*") do (
      if exist "%%D\CSiAPIv1.dll" set "ETABS=%%D"
    )
  )
)
if "%ETABS%"=="" goto ETABS_YOK
echo  ETABS: %ETABS%
echo.

if exist "%IS%" rmdir /s /q "%IS%"
mkdir "%IS%\%AD%\eklenti" "%IS%\%AD%\bagimsiz" >nul 2>&1

REM --- 3) Eklenti ---
echo  [1/4] Eklenti derleniyor...
dotnet build "%PORT%\src\KirisDonePlugin\KirisDonePlugin.csproj" -c Release -p:EtabsPath="%ETABS%" -v quiet -nologo
if errorlevel 1 goto DERLEME_HATASI
set "EKLENTI=%LOCALAPPDATA%\KirisDone-derleme\KirisDonePlugin\bin\Release\net8.0-windows"
if not exist "%EKLENTI%\KirisDonePlugin.dll" goto DERLEME_HATASI
xcopy "%EKLENTI%\*" "%IS%\%AD%\eklenti\" /E /Y /I >nul
REM CSiAPIv1.dll pakette OLMAMALI - ETABS'in kendisi yukluyor.
if exist "%IS%\%AD%\eklenti\CSiAPIv1.dll" del /q "%IS%\%AD%\eklenti\CSiAPIv1.dll"

REM --- 4) Bagimsiz exe: .NET'i ICINDE (self-contained) ---
REM  Hedef bilgisayarda internet yok, .NET Desktop Runtime indirilemez.
REM  NuGet.config kaynaklari bilerek temizliyor; win-x64 calisma zamani
REM  paketleri icin nuget.org burada ACIKCA veriliyor (bu bilgisayar
REM  internete bagli). Olmazsa runtime isteyen surume dusulur.
echo  [2/4] Bagimsiz program derleniyor (.NET icinde)...
set "TEKBASINA=1"
dotnet publish "%PORT%\src\KirisDone.App\KirisDone.App.csproj" -c Release -r win-x64 --self-contained true -p:RestoreSources=https://api.nuget.org/v3/index.json -o "%IS%\%AD%\bagimsiz" -v quiet -nologo
if errorlevel 1 (
  echo.
  echo        .NET icine gomulemedi ^(internet / NuGet^). Runtime isteyen
  echo        surum uretiliyor - hedefte .NET 8 Desktop Runtime GEREKIR.
  echo.
  set "TEKBASINA=0"
  rmdir /s /q "%IS%\%AD%\bagimsiz" >nul 2>&1
  mkdir "%IS%\%AD%\bagimsiz" >nul 2>&1
  dotnet publish "%PORT%\src\KirisDone.App\KirisDone.App.csproj" -c Release -o "%IS%\%AD%\bagimsiz" -v quiet -nologo
  if errorlevel 1 goto DERLEME_HATASI
)

REM --- 5) Betikler ve belgeler ---
echo  [3/4] Paket toplaniyor...
copy /y "%SABLON%\KUR.cmd" "%IS%\%AD%\" >nul
copy /y "%SABLON%\OKU-BENI.txt" "%IS%\%AD%\" >nul
copy /y "%SABLON%\SURUM.txt" "%IS%\%AD%\" >nul
copy /y "%SABLON%\BASLAT.cmd" "%IS%\%AD%\bagimsiz\" >nul
>>"%IS%\%AD%\SURUM.txt" echo.
>>"%IS%\%AD%\SURUM.txt" echo Paket uretildi : %DATE% %TIME%
>>"%IS%\%AD%\SURUM.txt" echo Derleme ETABS  : %ETABS%
if "%TEKBASINA%"=="1" (
  >>"%IS%\%AD%\SURUM.txt" echo Bagimsiz exe   : .NET icinde ^(hedefte kurulum gerekmez^)
) else (
  >>"%IS%\%AD%\SURUM.txt" echo Bagimsiz exe   : .NET 8 Desktop Runtime ISTER
)

REM --- 6) Drive'a: klasor + zip ---
echo  [4/4] Drive'a yaziliyor...
if exist "%KOK%%AD%" rmdir /s /q "%KOK%%AD%"
xcopy "%IS%\%AD%\*" "%KOK%%AD%\" /E /Y /I >nul
if exist "%KOK%%AD%.zip" del /q "%KOK%%AD%.zip"
powershell -NoProfile -Command "Compress-Archive -Path '%IS%\%AD%' -DestinationPath '%IS%\%AD%.zip' -Force"
if exist "%IS%\%AD%.zip" copy /y "%IS%\%AD%.zip" "%KOK%" >nul

echo.
echo  ============================================================
echo   HAZIR:
echo     %KOK%%AD%.zip
echo.
echo   Zip'i USB ile diger bilgisayara tasi, bir klasore AC,
echo   ETABS kapaliyken KUR.cmd'ye cift tikla.
echo  ============================================================
echo.
start "" "%KOK%"
pause
exit /b 0

:SDK_YOK
echo  HATA: .NET SDK bulunamadi. Paket bu bilgisayarda derlenir;
echo  .NET 8 SDK kurulu olmali.
echo.
pause
exit /b 1

:ETABS_YOK
echo  HATA: ETABS bulunamadi (derleme CSiAPIv1.dll referansini ETABS'ten alir).
echo.
pause
exit /b 1

:DERLEME_HATASI
echo.
echo  HATA: Derleme basarisiz. Yukaridaki mesajlari gonderin.
echo.
pause
exit /b 1

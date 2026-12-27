@echo off
setlocal
title KirisDone - ETABS eklentisi kurulumu

REM ------------------------------------------------------------------
REM  Yollar betigin KENDI konumundan turetilir (%~dp0).
REM  Klasor adinda Turkce karakter olabilir ve .cmd dosyalari cmd.exe'nin
REM  OEM kod sayfasiyla okunur; yol duz metin yazilirsa karakterler
REM  bozulur ve klasor bulunamaz. %~dp0 bu sorunu ortadan kaldirir.
REM  Bu dosyanin ICINDE de bilerek Turkce karakter YOK.
REM ------------------------------------------------------------------
set "KOK=%~dp0"
set "KAYNAK=%KOK%eklenti"
set "HEDEF=C:\ETABSPlugins\KirisDone-v5"

echo.
echo  ============================================================
echo    KirisDone - ETABS eklentisi kurulumu
echo  ============================================================
echo.

REM --- 1) ETABS acikken eklenti DLL'leri KILITLIDIR -----------------
tasklist /fi "imagename eq ETABS.exe" 2>nul | find /i "ETABS.exe" >nul
if not errorlevel 1 goto ETABS_ACIK

REM --- 2) Paket saglam mi? ------------------------------------------
if not exist "%KAYNAK%\KirisDonePlugin.dll" goto PAKET_YOK

REM --- 3) ETABS kurulu mu? -----------------------------------------
REM  DIKKAT: "Computers and Structures" altinda SAP2000, SAFE ve
REM  CSiBridge de CSiAPIv1.dll icerir. SADECE "ETABS" ile baslayan
REM  klasorlere bakiliyor - yoksa yanlis program secilir.
set "ETABS="
for %%B in ("C:\Program Files\Computers and Structures" "C:\Program Files (x86)\Computers and Structures") do (
  if exist "%%~B" (
    for /d %%D in ("%%~B\ETABS*") do (
      if exist "%%D\CSiAPIv1.dll" set "ETABS=%%D"
    )
  )
)
if "%ETABS%"=="" goto ETABS_YOK
echo  [1/4] ETABS bulundu:
echo        %ETABS%

REM --- 4) ETABS'in CALISMA ZAMANI uygun mu? -------------------------
REM  Eklenti net8.0-windows olarak derlendi. Bunu ancak .NET 8 (veya
REM  daha yenisi) uzerinde kosan bir ETABS yukleyebilir. .NET Framework
REM  tabanli eski ETABS'lar bu DLL'i HIC yukleyemez; alinan hata API
REM  uyusmazligi degil, dogrudan "assembly yuklenemedi" olur. Bu yuzden
REM  kurmadan ONCE bakiliyor - yoksa sorun ancak ETABS'ta ortaya cikar.
if not exist "%ETABS%\ETABS.runtimeconfig.json" goto ESKI_ETABS
findstr /i /r /c:"net[89]\.0" /c:"net[1-9][0-9]\.0" "%ETABS%\ETABS.runtimeconfig.json" >nul
if errorlevel 1 goto ESKI_RUNTIME
echo  [2/4] Calisma zamani uygun (ETABS .NET 8 veya daha yenisi).

REM --- 5) Kopyala ---------------------------------------------------
if not exist "%HEDEF%" mkdir "%HEDEF%" >nul 2>&1
xcopy "%KAYNAK%\*" "%HEDEF%\" /E /Y /I >nul
if errorlevel 1 goto KOPYA_HATASI
echo  [3/4] Dosyalar kopyalandi:
echo        %HEDEF%

REM  CSiAPIv1.dll bu klasorde OLMAMALI - ETABS zaten yukluyor, ikinci
REM  kopya tip cakismasina yol acar ve eklenti InvalidCastException
REM  ile duser. DLL her zaman host ETABS'ten gelmeli.
if exist "%HEDEF%\CSiAPIv1.dll" del /q "%HEDEF%\CSiAPIv1.dll"
echo  [4/4] Tamam.
echo.

for %%F in ("%HEDEF%\KirisDonePlugin.dll") do echo    KirisDonePlugin.dll   %%~tF
for %%F in ("%HEDEF%\KirisDone.Etabs.dll") do echo    KirisDone.Etabs.dll   %%~tF
echo.
echo  ------------------------------------------------------------
echo   SIMDI ETABS'TA YAPILACAKLAR (ilk kurulumda BIR KEZ):
echo.
echo     1. ETABS'i ac
echo     2. Tools  ^>  Add/Show Plugins
echo     3. Varsa ESKI "KirisDone" kaydini SIL
echo     4. Add  ^>  asagidaki dosyayi sec  ^>  OK
echo.
echo        %HEDEF%\KirisDonePlugin.dll
echo.
echo     5. Tools menusunden calistir
echo.
echo   Daha sonraki guncellemelerde bu betigi calistirmak YETER -
echo   kayit ayni yeri gosterdigi icin yeniden kaydetmeye gerek yok.
echo  ------------------------------------------------------------
echo.
pause
exit /b 0

:ESKI_ETABS
echo.
echo  DURDURULDU: Bu ETABS .NET Framework tabanli gorunuyor.
echo.
echo    %ETABS%
echo    (ETABS.runtimeconfig.json bulunamadi)
echo.
echo  Eklenti .NET 8 icin derlendi; boyle bir ETABS onu YUKLEYEMEZ.
echo  Kurulum YAPILMADI - bozuk bir kurulum birakmamak icin.
echo.
echo  Cozum: ETABS'i .NET 8 tabanli bir surume yukseltin. (Bu makinede
echo  gelistirilen ve denenen surum ETABS 23'tur.)
echo.
pause
exit /b 2

:ESKI_RUNTIME
echo.
echo  DURDURULDU: ETABS'in .NET surumu yeterli degil.
echo.
type "%ETABS%\ETABS.runtimeconfig.json" | findstr /i /c:"tfm" /c:"version"
echo.
echo  Eklenti net8.0 olarak derlendi. .NET'te ileri dogru uyumluluk var
echo  (net8.0 bir DLL, .NET 9/10 uzerinde de calisir) ama GERIYE dogru
echo  yoktur: net6/net7 uzerinde kosan bir ETABS onu yukleyemez.
echo  Kurulum YAPILMADI.
echo.
pause
exit /b 2

:ETABS_ACIK
echo  HATA: ETABS SU AN ACIK.
echo.
echo  Eklenti dosyalari ETABS tarafindan kilitleniyor, uzerine yazilamaz.
echo  Once ETABS'i kapatin, sonra bu betigi tekrar calistirin.
echo.
pause
exit /b 1

:PAKET_YOK
echo  HATA: Eklenti dosyalari bulunamadi:
echo         %KAYNAK%\KirisDonePlugin.dll
echo.
echo  Bu betigi "eklenti" klasoruyle BIRLIKTE kopyaladiginizdan emin olun.
echo  Klasorun tamamini tasiyin, tek dosyayi degil.
echo.
pause
exit /b 1

:ETABS_YOK
echo  HATA: Bu bilgisayarda ETABS kurulumu bulunamadi.
echo.
echo  Aranan yerler:
echo    C:\Program Files\Computers and Structures\ETABS*
echo    C:\Program Files (x86)\Computers and Structures\ETABS*
echo.
echo  ETABS baska bir yere kuruluysa eklenti yine calisir; kurulumu
echo  elle yapin: "eklenti" klasorunun icindekileri su klasore kopyalayin
echo    %HEDEF%
echo  ve ETABS'ta Tools ^> Add/Show Plugins ile KirisDonePlugin.dll'i ekleyin.
echo.
pause
exit /b 1

:KOPYA_HATASI
echo  HATA: Kopyalanamadi:
echo         %HEDEF%
echo.
echo  Bu betigi YONETICI OLARAK calistirmayi deneyin
echo  (sag tik  ^>  Yonetici olarak calistir).
echo.
pause
exit /b 1

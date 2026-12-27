@echo off
rem SENTETIK SINAMA - KirisDone'u uretilmis modellerle ve butun ayar surumleriyle sinar.
rem Gerekenler: .NET 8 SDK, Python 3, openpyxl ve ezdxf (pip install openpyxl ezdxf).
setlocal
cd /d "%~dp0"
echo [1/4] kosucu derleniyor...
dotnet build kosucu\Sinama.csproj -c Release -nologo -v q || goto hata
echo [2/4] 9 senaryo x 2 model x 16 ayar surumu kosuluyor (birkac dakika)...
python matris.py "%TEMP%\kirisdone-sinama" 2 sonuc || goto hata
echo [3/4] elle secim (2. sayfa) ciktilara yansiyor mu...
for %%m in (konut-1 ofis-1 konsol-1 karisik-1) do python elle.py "%TEMP%\kirisdone-sinama\%%m.xlsx" "%TEMP%\kirisdone-elle" 3
echo [4/4] rastgele (fuzz) 40 model...
if not exist "%TEMP%\kirisdone-fuzz" mkdir "%TEMP%\kirisdone-fuzz"
python rastgele.py "%TEMP%\kirisdone-fuzz" 1 40 > "%TEMP%\kirisdone-fuzz\ozet.txt"
type "%TEMP%\kirisdone-fuzz\ozet.txt" | findstr /b /c:"TOPLAM"
echo.
echo Rapor: %TEMP%\kirisdone-sinama\sonuc.txt
start "" notepad "%TEMP%\kirisdone-sinama\sonuc.txt"
exit /b 0
:hata
echo HATA - yukaridaki mesaja bakin.
pause
exit /b 1

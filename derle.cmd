@echo off
REM Belge Tarayici - derle betigi
REM .NET Framework csc.exe kullanir; ek kurulum gerekmez.

setlocal
set FX=%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319
set CSC=%FX%\csc.exe
set SRC=%~dp0src
set OUT=%~dp0BelgeTarayici.exe

if not exist "%CSC%" (
  echo HATA: "%CSC%" bulunamadi.
  echo .NET Framework 4.x gerekiyor.
  exit /b 1
)

echo Derleniyor...
"%CSC%" /nologo /target:winexe /platform:x64 /optimize+ /langversion:5 /unsafe /warn:2 ^
 /out:"%OUT%" ^
 /r:"%FX%\System.dll" ^
 /r:"%FX%\System.Core.dll" ^
 /r:"%FX%\System.Drawing.dll" ^
 /r:"%FX%\System.Windows.Forms.dll" ^
 /r:"%FX%\Microsoft.CSharp.dll" ^
 "%SRC%\Scanner.cs" "%SRC%\Pdf.cs" "%SRC%\PdfBelge.cs" "%SRC%\PdfMerge.cs" ^
 "%SRC%\Ui.cs" "%SRC%\BirlestirForm.cs"

if errorlevel 1 (
  echo.
  echo DERLEME BASARISIZ.
  exit /b 1
)

echo Tamam: %OUT%
endlocal
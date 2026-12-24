@echo off
setlocal
set CSC=C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe
set WPF=C:\Windows\Microsoft.NET\Framework64\v4.0.30319\WPF

if not exist "%CSC%" (
    echo Error: .NET Framework 4.x compiler not found at %CSC%
    pause
    exit /b 1
)

echo Building StickyNotesNative.exe...
"%CSC%" /target:winexe /win32icon:"%~dp0app.ico" /out:"%~dp0StickyNotesNative.exe" ^
    /r:"%WPF%\PresentationFramework.dll" ^
    /r:"%WPF%\PresentationCore.dll" ^
    /r:"%WPF%\WindowsBase.dll" ^
    /r:System.Xaml.dll ^
    /r:System.Windows.Forms.dll ^
    /r:System.Drawing.dll ^
    /r:System.Xml.dll ^
    "%~dp0StickyNotesNative.cs"

if %ERRORLEVEL% EQU 0 (
    echo Build succeeded: %~dp0StickyNotesNative.exe
) else (
    echo Build failed!
)
endlocal

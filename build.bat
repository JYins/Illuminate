@echo off
setlocal

set "CSC=C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" (
    echo [ERROR] Built-in .NET Framework C# compiler not found at:
    echo         %CSC%
    exit /b 1
)

if not exist "dist" mkdir "dist"

echo [1/2] Generating multi-resolution icon (assets\app.ico and assets\logo.png)...
"%CSC%" /nologo /out:"dist\GenerateIcon.exe" /r:System.Drawing.dll "src\GenerateIcon.cs"
if errorlevel 1 exit /b 1
"dist\GenerateIcon.exe" "assets\app.ico"
del /q "dist\GenerateIcon.exe" 2>nul

echo [2/2] Building dist\Illuminate.exe...
"%CSC%" /nologo /target:winexe /optimize+ ^
    /win32icon:"assets\app.ico" ^
    /out:"dist\Illuminate.exe" ^
    /r:System.dll ^
    /r:System.Drawing.dll ^
    /r:System.Windows.Forms.dll ^
    /r:System.Management.dll ^
    /r:System.Web.Extensions.dll ^
    "src\Illuminate.cs"

if errorlevel 1 (
    echo [ERROR] Build failed.
    exit /b 1
)

echo.
echo [DONE] Built successfully: dist\Illuminate.exe
endlocal

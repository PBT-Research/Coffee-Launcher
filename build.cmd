@echo off
rem Builds CoffeeLauncher.exe from src\CoffeeLauncher.cs. No downloads, no NuGet packages.
rem Uses the C# compiler from Visual Studio 2022 if it is installed (any edition), otherwise the one that comes
rem with Windows itself (.NET Framework 4, in C:\Windows\Microsoft.NET). Both work.
setlocal
cd /d "%~dp0"
set CSC=
call :try "%ProgramFiles%\Microsoft Visual Studio\2022\Community"
call :try "%ProgramFiles%\Microsoft Visual Studio\2022\Professional"
call :try "%ProgramFiles%\Microsoft Visual Studio\2022\Enterprise"
call :try "%ProgramFiles(x86)%\Microsoft Visual Studio\2022\BuildTools"
if not defined CSC set CSC="%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
echo Compiler: %CSC%
%CSC% /nologo /target:winexe /optimize+ /platform:anycpu /out:CoffeeLauncher.exe /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Core.dll /r:System.Management.dll src\CoffeeLauncher.cs
if errorlevel 1 (echo BUILD FAILED & exit /b 1)
echo Built CoffeeLauncher.exe. Its SHA-256 fingerprint:
powershell -NoProfile -Command "(Get-FileHash CoffeeLauncher.exe -Algorithm SHA256).Hash"
exit /b 0

:try
if defined CSC exit /b 0
if exist "%~1\MSBuild\Current\Bin\Roslyn\csc.exe" set CSC="%~1\MSBuild\Current\Bin\Roslyn\csc.exe"
exit /b 0

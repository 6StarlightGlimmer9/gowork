@echo off
chcp 65001 >nul
setlocal
set "NET=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319"
set "CSC=%NET%\csc.exe"
set "WPF=%NET%\WPF"

if not exist "%CSC%" (
  echo 未找到系统自带的 C# 编译器：%CSC%
  echo 请使用 Windows 10/11 自带的 .NET Framework 4.x 环境。
  pause
  exit /b 1
)

if not exist "%~dp0app.ico" (
  echo 缺少图标文件：%~dp0app.ico
  pause
  exit /b 1
)

echo 正在编译 UrlGlass.exe ...
"%CSC%" /nologo /target:winexe /platform:anycpu /optimize+ /codepage:65001 /out:"%~dp0..\UrlGlass.exe" ^
  /r:"%WPF%\PresentationFramework.dll" ^
  /r:"%WPF%\PresentationCore.dll" ^
  /r:"%WPF%\WindowsBase.dll" ^
  /r:"%NET%\System.Xaml.dll" ^
  /r:"%NET%\System.dll" ^
  /r:"%NET%\System.Core.dll" ^
  /r:"%NET%\System.Xml.dll" ^
  /resource:"%~dp0urls.txt" ^
  /resource:"%~dp0app.ico" ^
  /win32icon:"%~dp0app.ico" ^
  "%~dp0Program.cs"

if errorlevel 1 (
  echo.
  echo 编译失败，请检查上方错误信息。
  pause
  exit /b 1
)
echo.
echo 编译完成：%~dp0..\UrlGlass.exe
pause

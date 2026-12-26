@echo off
rem Builds with the compiler included in Windows (.NET Framework 4); no Visual Studio needed.
setlocal
cd /d "%~dp0"
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist "%CSC%" set CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe
set OPTIONS=/nologo /codepage:65001 /utf8output /platform:anycpu /optimize+ /warn:4 /warnaserror+
set REFERENCES=/r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Web.Extensions.dll /r:System.Security.dll
if not exist bin mkdir bin

"%CSC%" %OPTIONS% %REFERENCES% /target:exe /main:OrderPrintClient.Tests.TestRunner /out:bin\tests.exe src\*.cs tests\*.cs || exit /b 1
bin\tests.exe || exit /b 1
"%CSC%" %OPTIONS% %REFERENCES% /target:winexe /win32manifest:app.manifest /out:bin\order-print-client.exe src\*.cs || exit /b 1
echo Built bin\order-print-client.exe

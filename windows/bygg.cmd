@echo off
cd /d %~dp0
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
"%CSC%" /nologo /codepage:65001 /target:winexe /optimize+ /out:Dayscape.exe /win32icon:ikon.ico /win32manifest:app.manifest /resource:cities.txt,cities.txt /resource:heif.exe,heif.exe /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Web.Extensions.dll /r:System.Device.dll /lib:%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\WPF /r:PresentationCore.dll /r:WindowsBase.dll /r:System.Xaml.dll /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll Dayscape.cs Photos.cs T.cs Fluent.cs Look.cs

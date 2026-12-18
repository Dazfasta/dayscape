@echo off
cd /d %~dp0
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
"%CSC%" /nologo /codepage:65001 /target:winexe /optimize+ /out:Dayscape.exe /win32icon:ikon.ico /win32manifest:app.manifest /resource:dunes.zip,dunes.zip /resource:cities.txt,cities.txt /resource:heif.exe,heif.exe /resource:sketches\beach.jpg,beach.jpg /resource:sketches\cliffs.jpg,cliffs.jpg /resource:sketches\lake.jpg,lake.jpg /resource:sketches\desert.jpg,desert.jpg /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Web.Extensions.dll /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll Dayscape.cs T.cs Fluent.cs

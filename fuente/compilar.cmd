@echo off
rem Compila NyxSound.exe con el compilador que ya trae Windows.
cd /d "%~dp0"
set F=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319
"%F%\csc.exe" /nologo /codepage:65001 /optimize+ /platform:x64 /target:winexe /out:..\NyxSound.exe /win32icon:icono.ico /resource:Ventana.xaml,Ventana.xaml /resource:letras.txt,letras.txt /resource:calavera.png,calavera.png /resource:espinas.png,espinas.png /lib:"%F%\WPF" /r:PresentationFramework.dll,PresentationCore.dll,WindowsBase.dll,System.Xaml.dll,System.Windows.Forms.dll,System.Drawing.dll Audio.cs Receptor.cs Prueba.cs Historial.cs Nucleo.cs Ornamentos.cs Dibujo.cs App.cs

@echo off
rem Builds "Zapkin Setup.exe" with the compiler that comes with Windows. Nothing to install first.
cd /d "%~dp0"
set net=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319
"%net%\csc.exe" /nologo /target:winexe /optimize+ /out:"..\Zapkin Setup.exe" /win32icon:app.ico /win32manifest:app.manifest ^
  /resource:app.ico,app.ico /resource:manager.xaml,manager.xaml /resource:setup.xaml,setup.xaml /resource:styles.xaml,styles.xaml ^
  /lib:"%net%\WPF" /r:PresentationFramework.dll /r:PresentationCore.dll /r:WindowsBase.dll /r:UIAutomationClient.dll /r:UIAutomationTypes.dll ^
  /r:System.Xaml.dll /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:Microsoft.CSharp.dll ^
  app.cs manager.cs levels.cs reminder.cs setup.cs zapkin.cs

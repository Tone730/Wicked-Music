@echo off
set FW=C:\Windows\Microsoft.NET\Framework64\v4.0.30319
"%FW%\csc.exe" /nologo /target:winexe /out:WickedMusic.exe /win32icon:WickedMusic.ico /win32manifest:app.manifest /reference:System.Runtime.Serialization.dll,System.Xaml.dll,System.Windows.Forms.dll,System.Drawing.dll,"%FW%\WPF\PresentationFramework.dll","%FW%\WPF\PresentationCore.dll","%FW%\WPF\WindowsBase.dll" AssemblyInfo.cs Models.cs AudioEngine.cs WpfArtGenerator.cs MainWindow.cs
if %ERRORLEVEL% NEQ 0 (
    echo Build failed!
    exit /b %ERRORLEVEL%
)
echo Built WickedMusic.exe successfully!
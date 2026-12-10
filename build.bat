@echo off
setlocal
powershell -NoProfile -Command "[IO.File]::WriteAllBytes('WickedMusic.ico', [Convert]::FromBase64String((Get-Content 'WickedMusic.ico.base64' -Raw)))"
if %ERRORLEVEL% NEQ 0 exit /b %ERRORLEVEL%

where msbuild >nul 2>nul
if %ERRORLEVEL% NEQ 0 (
    echo MSBuild was not found. Install Visual Studio Build Tools with the .NET Framework 4.7.2 targeting pack.
    exit /b 1
)

msbuild WickedMusic.csproj /restore /m /p:Configuration=Release /p:Platform=x64
if %ERRORLEVEL% NEQ 0 (
    echo Build failed!
    exit /b %ERRORLEVEL%
)
echo Built WickedMusic.exe successfully!

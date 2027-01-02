@echo off
rem Makes Desktop and Start Menu shortcuts to the app, with its icon.
rem Keep this beside the app. Run it again if you move the folder.
setlocal
set "BP_EXE=%~dp0bp_explorer_checklist.exe"
if not exist "%BP_EXE%" goto missing

"%SystemRoot%\System32\WindowsPowerShell\v1.0\powershell.exe" -NoProfile -Command "$ErrorActionPreference='Stop'; $shell=New-Object -ComObject WScript.Shell; foreach($folder in 'Desktop','Programs'){ $path=Join-Path ([Environment]::GetFolderPath($folder)) 'BP Explorer Checklist.lnk'; $link=$shell.CreateShortcut($path); $link.TargetPath=$env:BP_EXE; $link.WorkingDirectory=[IO.Path]::GetDirectoryName($env:BP_EXE); $link.IconLocation=$env:BP_EXE+',0'; $link.Save(); Write-Host ('Created '+$path) }"
if errorlevel 1 goto failed
pause
exit /b 0

:missing
echo bp_explorer_checklist.exe is not next to this script.
echo Unzip the whole download into a folder, then run this from there.
pause
exit /b 1

:failed
echo.
echo Could not create the shortcuts. To make one by hand, right-click bp_explorer_checklist.exe.
pause
exit /b 1

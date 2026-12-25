@echo off
rem Builds everything for a release. Optional argument: the game folder.
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0src\release.ps1" %*
if not "%RCRA_NO_PAUSE%"=="1" pause

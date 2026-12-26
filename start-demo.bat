@echo off
chcp 65001 >nul
cd /d "%~dp0"
title Lead Agent demo
where dotnet >nul 2>nul || (echo Нужен .NET 10 SDK: https://dotnet.microsoft.com/download & pause & exit /b)
dotnet run --project src\LeadAgent -c Release -- --demo
pause

@echo off
rem Starts the ProHorizon Task Portal on http://localhost:4000 (needs the .NET 10 SDK and SQL Server - see README.md)
cd /d "%~dp0api"
where dotnet >nul 2>nul || (echo .NET SDK not found. Install it from https://dotnet.microsoft.com/download/dotnet/10.0 & pause & exit /b 1)
echo Starting ProHorizon Task Portal... open http://localhost:4000 when you see "Now listening". Press Ctrl+C to stop.
dotnet run
pause

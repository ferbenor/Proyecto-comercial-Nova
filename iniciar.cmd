@echo off
setlocal
cd /d "%~dp0"
if errorlevel 1 exit /b 1

where dotnet >nul 2>&1
if errorlevel 1 (
    echo No se encontro dotnet. Instala el SDK de .NET 10 y vuelve a intentarlo.
    exit /b 1
)

if not exist appsettings.Local.json (
    copy /y appsettings.Local.ejemplo.json appsettings.Local.json >nul
    echo Se creo appsettings.Local.json. Escribe en "Clave" la clave de tu usuario postgres y vuelve a ejecutar.
    notepad appsettings.Local.json
    exit /b 1
)

echo Limpiando Comercial Nova...
dotnet clean Nova.csproj
if errorlevel 1 exit /b 1

echo.
echo Iniciando Comercial Nova...
dotnet run --project Nova.csproj
exit /b %errorlevel%

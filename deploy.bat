@echo off
setlocal
cd /d "%~dp0"

rem Publica Comercial Nova en un sitio de IIS.
rem Uso: deploy.bat [carpeta-destino] [grupo-de-aplicaciones]
rem Ejemplo: deploy.bat C:\sitios\nova nova

set PROJ=Nova.csproj
set DST=%~1
if "%DST%"=="" set DST=C:\sitios\nova
set POOL=%~2
if "%POOL%"=="" set POOL=nova

echo ================================================
echo Deploy Comercial Nova
echo Destino: %DST%
echo Grupo de aplicaciones IIS: %POOL%
echo ================================================
echo.

where dotnet >nul 2>&1
if errorlevel 1 (
    echo ERROR: No se encontro dotnet. Instala el SDK de .NET 10.
    pause
    exit /b 1
)

if not exist "%DST%" (
    echo ERROR: El directorio de destino no existe: %DST%
    echo Crea la carpeta y el sitio en IIS primero.
    pause
    exit /b 1
)

echo [1/4] Poniendo sitio OFFLINE...
rem IIS detiene la aplicacion mientras exista app_offline.htm y libera los archivos
> "%DST%\app_offline.htm" echo ^<html^>^<body^>^<h1^>Comercial Nova se esta actualizando. Vuelve en un momento.^</h1^>^</body^>^</html^>

echo [2/4] Publicando en %DST%...
rem El web.config del servidor manda (reto de Let's Encrypt, ajustes de IIS): se respalda y se restaura.
rem Solo en el primer deploy, cuando no existe, queda el que genera dotnet publish.
set WEBCONFIG_PREVIO=
if exist "%DST%\web.config" (
    copy /y "%DST%\web.config" "%DST%\web.config.deploy" >nul
    set WEBCONFIG_PREVIO=1
)
rem publish compila en Release; no borra appsettings.Local.json ni wwwroot\uploads del servidor
dotnet publish %PROJ% -c Release -o "%DST%"
set RESULTADO=%errorlevel%
if defined WEBCONFIG_PREVIO (
    move /y "%DST%\web.config.deploy" "%DST%\web.config" >nul
    echo Se conservo el web.config del servidor.
)
if not "%RESULTADO%"=="0" (
    echo ERROR: Publicacion fallida. El sitio queda con la version anterior.
    del "%DST%\app_offline.htm" 2>nul
    pause
    exit /b 1
)

echo [3/4] Revisando configuracion del servidor...
if not exist "%DST%\appsettings.Local.json" (
    copy /y appsettings.Local.ejemplo.json "%DST%\appsettings.Local.json" >nul
    echo.
    echo FALTA LA CLAVE: se creo %DST%\appsettings.Local.json
    echo Escribe en "Clave" la clave del usuario postgres del servidor
    echo y vuelve a ejecutar deploy.bat. El sitio queda OFFLINE hasta entonces.
    pause
    exit /b 1
)
if not exist "%DST%\wwwroot\uploads\productos" mkdir "%DST%\wwwroot\uploads\productos"
rem El grupo de aplicaciones necesita escribir las imagenes de productos (requiere consola de administrador)
icacls "%DST%\wwwroot\uploads" /grant "IIS AppPool\%POOL%:(OI)(CI)M" >nul 2>&1
if errorlevel 1 echo AVISO: no se pudo dar permiso de escritura a "IIS AppPool\%POOL%" en wwwroot\uploads. Ejecuta como administrador.

echo [4/4] Poniendo sitio ONLINE...
del "%DST%\app_offline.htm" 2>nul

echo.
echo ================================================
echo Deploy completado.
echo ================================================
"%SystemRoot%\System32\timeout.exe" /T 5 /NOBREAK >nul

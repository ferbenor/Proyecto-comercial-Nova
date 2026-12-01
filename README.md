# Comercial Nova

Prototipo web de ventas e inventario para el caso de estudio "Una empresa que creció más rápido que su tecnología" (Lenguajes de Programación, UEES).

- Lenguaje: C# 14 sobre .NET 10
- Framework: ASP.NET Core MVC (controladores) + Razor Pages (vistas)
- Base de datos: PostgreSQL 16 local, acceso con Npgsql
- Cliente: HTML, CSS y JavaScript (responsive, funciona en celular)

## Requisitos

1. SDK de .NET 10.
2. PostgreSQL 16 instalado y en ejecución en `localhost:5432`, usuario `postgres`.

## Configuración

`appsettings.json` trae el servidor, puerto, base (`nova`) y usuario. La clave **no** se versiona, porque cada integrante tiene la suya. Cada uno debe hacer esto una sola vez:

1. Copiar `appsettings.Local.ejemplo.json` con el nombre `appsettings.Local.json`, en la misma carpeta que `Nova.csproj`. Ese archivo está en `.gitignore` y no se sube.
2. En `"Clave"`, escribir la clave del usuario `postgres` que se puso al instalar PostgreSQL. Si el puerto o el usuario son distintos, cambiarlos ahí mismo.

```json
{
  "BaseDatos": { "Usuario": "postgres", "Clave": "la-clave-de-tu-postgres" }
}
```

También se puede usar la variable de entorno `BaseDatos__Clave`. Si la clave falta o es incorrecta, la aplicación se detiene al iniciar con un mensaje que lo indica. `iniciar.cmd` crea el archivo a partir del ejemplo si no existe.

## Ejecutar

Desde PowerShell, en la carpeta del proyecto:

```powershell
.\iniciar.cmd
```

o directamente:

```powershell
dotnet run --project Nova.csproj
```

Desde Visual Studio: abrir `Nova.slnx`, verificar que `Nova` sea el proyecto de inicio y presionar F5. Se compila en Debug y el navegador se abre solo en `http://localhost:5180` (perfil `Nova` de `Properties/launchSettings.json`).

Abrir `http://localhost:5180`. Al iniciar, la aplicación:

1. Crea la base `nova` si no existe.
2. Aplica `Datos/esquema.sql` (tablas, restricciones, funciones del panel). Es idempotente.
3. Carga datos de demostración solo si no existen (no reinicia el stock).

## Publicar en IIS

`deploy.bat` publica la aplicación en un sitio de IIS del servidor:

```powershell
.\deploy.bat C:\sitios\nova nova
```

El primer parámetro es la carpeta del sitio y el segundo el grupo de aplicaciones de IIS (por defecto `C:\sitios\nova` y `nova`). El script pone el sitio fuera de línea con `app_offline.htm`, ejecuta `dotnet publish` en Release, revisa la configuración y vuelve a ponerlo en línea.

Requisitos del servidor, una sola vez:

1. ASP.NET Core 10 Hosting Bundle y PostgreSQL 16.
2. Un sitio de IIS propio (por ejemplo `nova.midominio.com`) que apunte a la carpeta, con HTTPS. La aplicación debe estar en la raíz del sitio, no en un subdirectorio, porque las pantallas llaman a `/api/...`. Sin HTTPS no se puede iniciar sesión, porque en producción la cookie de sesión solo viaja cifrada.
3. `appsettings.Local.json` en la carpeta del sitio con la clave de PostgreSQL del servidor. Si no existe, el primer deploy lo crea desde el ejemplo y deja el sitio fuera de línea hasta que se escriba la clave. Ese archivo, las imágenes subidas (`wwwroot/uploads`) y la base de datos no se tocan en los siguientes deploys.
4. Ejecutar el script como administrador la primera vez, para dar permiso de escritura en `wwwroot\uploads` al grupo de aplicaciones.

El sitio publicado (`nova.sisfac.com`) pasa por el proxy de Cloudflare, que da la protección contra DDoS y fuerza HTTPS. La aplicación toma la IP real del visitante de `CF-Connecting-IP` solo cuando la conexión viene de Cloudflare, para que el límite de solicitudes cuente por visitante.

El `web.config` del sitio pertenece al servidor y no se versiona: `deploy.bat` lo respalda antes de publicar y lo restaura después (solo en el primer deploy queda el que genera `dotnet publish`). El de `nova.sisfac.com` tiene dos partes: el handler de ASP.NET Core para todo el sitio y un bloque `<location path=".well-known/acme-challenge">` que quita ese handler para que IIS sirva los retos de Let's Encrypt como archivos estáticos. En ese servidor, `/.well-known` es un directorio virtual hacia la carpeta compartida `C:\inetpub\letscrypt`. Así el certificado se renueva aunque la aplicación esté detenida o en mantenimiento.

## Usuarios de prueba

| Rol | Correo | Clave |
| --- | --- | --- |
| Administrador | admin@nova.local | Admin2026 |
| Vendedor | ana.torres@nova.local | Vende2026 |
| Vendedor | luis.mendoza@nova.local | Vende2026 |
| Vendedor | carla.vera@nova.local | Vende2026 |

El administrador entra al panel; el vendedor entra directo a la pantalla de ventas.

## Pruebas automatizadas

```powershell
dotnet test pruebas/Nova.Pruebas
```

Las pruebas usan una base aparte (`nova_pruebas`) que se borra y se crea en cada corrida. Incluyen venta válida, venta inválida con reversión, cantidad cero, producto inexistente, **20 vendedores simultáneos por la última unidad**, dos ventas que suman más que el stock, reintento sin duplicar, edición concurrente con conflicto de versión, restricción de stock no negativo login y comprobante de venta. Detalle en [documentación/Guia_tecnica.md](documentación/Guia_tecnica.md).

## Estructura

```
Controllers/   Controladores MVC de la API (reciben la solicitud y delegan)
Servicios/     Interfaces (Contratos.cs) y reglas de negocio con PostgreSQL
Models/        Modelo de dominio: Producto, Venta, LineaVenta
Dtos/          Datos de entrada y salida en JSON, con validaciones
Datos/         esquema.sql, opciones de conexión e inicializador
Pages/, Views/ Vistas Razor
wwwroot/       CSS, JavaScript e imágenes
pruebas/       Proyecto xUnit con pruebas contra PostgreSQL real
```

## Documentación

- [documentación/Guia_tecnica.md](documentación/Guia_tecnica.md): arquitectura, modelo de datos, solución de cada problema del caso, control de sesión, pruebas y API.
- [documentación/Guia_del_equipo.md](documentación/Guia_del_equipo.md): para todo el equipo. Qué hace el sistema, cómo abrirlo y en qué archivo y línea está cada parte que pueden preguntar.
- [documentación/Guia_de_defensa.md](documentación/Guia_de_defensa.md): guion de la sustentación, demostración paso a paso y respuestas a las preguntas del caso.
- `documentación/imagenes_productos/`: una imagen por producto de demostración (`<SKU>.jpg`), de Wikimedia Commons con licencia libre (ver `CREDITOS.md`). Sirven para probar la carga de imágenes desde Productos, Editar.
- `documentación/Comercial_Nova.postman_collection.json`: colección de Postman con 30 solicitudes. Se importa en Postman y se ejecutan las carpetas en orden con la aplicación encendida.

La documentación de la etapa anterior con Supabase se eliminó del árbol de trabajo; sigue disponible en el historial de Git.

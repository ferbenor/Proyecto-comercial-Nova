# Contexto para agentes — Comercial Nova

Última actualización: 2026-11-28.

## Qué es

Prototipo universitario (Lenguajes de Programación, UEES) de ventas e inventario. ASP.NET Core 10 MVC + Razor Pages, PostgreSQL 16 local con Npgsql. Desde el 2026-11-28 **ya no usa Supabase**: autenticación, datos e imágenes son locales. La documentación de la etapa Supabase se eliminó el 2026-11-30 (queda en el historial de Git).

## Arquitectura

- `Controllers/`: controladores delgados de la API. Heredan de `CatalogoControllerBase`, que traduce `OperacionException` y errores de Npgsql a JSON `{ title, code }`.
- `Servicios/Contratos.cs`: interfaces. Implementaciones `Servicio*.cs` con SQL parametrizado. `AlmacenImagenesLocal` guarda en `wwwroot/uploads/productos` (ignorado por Git).
- `Models/`: `Producto` (Estado, PuedeVender) y `Venta`/`LineaVenta` (encapsula líneas y total).
- `Datos/esquema.sql`: tablas en español con `COMMENT ON` sin acentos, funciones `dashboard_resumen` y `dashboard_venta`. `InicializadorBaseDatos` crea la base, aplica el esquema y siembra datos demo con `ON CONFLICT DO NOTHING`.
- `Infrastructure/NovaSessionPolicy.cs`: aviso de inactividad 120 s, cierre 180 s, máximo 60 min; en cada solicitud verifica que el usuario siga activo y con el mismo rol.
- Login local: `usuarios.clave_hash` con `PasswordHasher` (PBKDF2).
- `Infrastructure/LimitesSolicitudes.cs`: rate limiting, 5 intentos de login por minuto (IP + correo), 300 solicitudes por minuto por usuario y 100 por IP sin sesión; responde 429 `DEMASIADAS_SOLICITUDES`.

## Reglas de negocio clave

- Venta: transacción única, descuento condicional `stock >= cantidad` en orden de id, `solicitud_id` único para reintentos. Precio y vendedor nunca vienen del navegador.
- Edición de producto: concurrencia optimista con `productos.version`; el formulario envía la versión leída, conflicto = 409 `CONFLICTO_VERSION`.
- Stock solo cambia por venta o por entrada (`/api/productos/{id}/stock`), siempre con movimiento en `movimientos_stock`.
- El dashboard devuelve JSON con claves en inglés por compatibilidad con `dashboard.js`; estados de venta y tipos de movimiento están en español (`completada`, `entrada`, `venta`).

## Ejecutar y probar

```powershell
.\iniciar.cmd                      # limpia y ejecuta
dotnet run --project Nova.csproj   # alternativa
dotnet test pruebas/Nova.Pruebas   # 14 pruebas contra PostgreSQL (base nova_pruebas)
```

Clave de PostgreSQL en `appsettings.Local.json` (`BaseDatos:Clave`, se crea copiando `appsettings.Local.ejemplo.json`) o `BaseDatos__Clave`; no versionarla. Si falta o es incorrecta, `InicializadorBaseDatos` detiene el arranque con un mensaje que lo explica. Usuarios demo en el README. Scripts de interfaz: `node scripts/pruebas/ventas-stock-ui.mjs` y `dashboard-tour.mjs`.

## Reglas de trabajo

- Nombres de tablas, campos, clases y métodos en español; comentarios de código y SQL en español sin acentos; textos visibles con ortografía completa.
- Scripts SQL idempotentes, sin DELETE previo.
- Controladores delgados; reglas en servicios y modelo; SQL siempre parametrizado.
- Documentar cambios de API en `documentación/Guia_tecnica.md` y en la colección `documentación/Comercial_Nova.postman_collection.json` (generada y verificada contra la app: 30 solicitudes).
- No versionar claves ni `appsettings.Local.json`.

## Última entrega

- 2026-11-28: migración de Supabase a PostgreSQL local. Esquema en español, servicios con interfaces, login local, imágenes en disco, concurrencia optimista en edición de productos (antes pendiente) y proyecto xUnit con 14 pruebas aprobadas (incluye 20 vendedores simultáneos). Verificado en navegador: login por rol, venta de la última unidad, panel y catálogo. Se eliminó la vinculación de cuentas de Supabase Auth.
- 2026-11-30: al confirmar una venta se abre el comprobante imprimible (`/api/ventas/{id}/comprobante`) y al cerrarlo la pantalla queda lista para otra venta. Prueba CP-14.
- 2026-11-30: se eliminó `documentación/historico-supabase/`. Nuevos `Guia_de_defensa.md` y colección de Postman para la API local.
- 2026-11-30: límite de solicitudes (rate limiting) en login y API. El informe ya no menciona Supabase: justifica PostgreSQL directamente y agrega la sección 5.7.
- 2026-11-30: diagrama de clases (`evidencias/fig_diagrama_clases.png`, Figura 2 del informe), tabla de 6 integrantes con un solo expositor, `Guia_del_equipo.md` (mapa del código), guion de 10 diapositivas en la guía de defensa e imágenes de productos en `documentación/imagenes_productos/` (Wikimedia Commons, créditos en `CREDITOS.md`).
- 2026-11-30: `deploy.bat` publica en IIS (`deploy.bat [destino] [grupo]`, por defecto `C:\sitios\nova`). `appsettings.Local.json` se lee en todos los entornos (antes solo en Development) y no se publica; tampoco se publican `wwwroot/uploads` ni `documentación`. Publicado en `https://nova.sisfac.com` (IIS en `C:\sitios\nova`, grupo `nova.sisfac.com`, detrás de Cloudflare). `ProxyCloudflare.cs`: IP real desde `CF-Connecting-IP` solo desde redes de Cloudflare. El reto ACME lo sirve IIS (no la aplicación) según el `web.config` del servidor, que `deploy.bat` conserva en cada publicación.

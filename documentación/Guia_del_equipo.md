# Guía del equipo: qué hace el sistema y dónde está cada cosa

Expone una sola persona, pero cualquiera de nosotros puede recibir una pregunta. Esta guía sirve para que todos sepamos lo mismo sin leer todo el código. Se lee en 15 minutos.

## El sistema en cinco líneas

1. Comercial Nova vendía productos sin stock y dos empleados se pisaban los cambios.
2. Hicimos una aplicación web en C# (ASP.NET Core MVC) con PostgreSQL.
3. Al vender, el servidor descuenta el stock dentro de una transacción con `UPDATE ... WHERE stock >= cantidad`. Si no alcanza, no se vende nada.
4. Al editar un producto se compara un número de versión. Si otro lo cambió antes, se avisa en lugar de sobrescribir.
5. Hay 14 pruebas automáticas que lo comprueban, incluida una con 20 vendedores comprando la última unidad al mismo tiempo.

## Cómo abrirlo en tu computadora

1. Instala el SDK de .NET 10 y PostgreSQL 16.
2. Copia `appsettings.Local.ejemplo.json` como `appsettings.Local.json` y escribe la clave de tu usuario `postgres`.
3. En Visual Studio abre `Nova.slnx` y presiona F5. Desde la consola usa `.\iniciar.cmd`.
4. Entra con `admin@nova.local` / `Admin2026` (administrador) o `ana.torres@nova.local` / `Vende2026` (vendedor).

Para buscar algo en Visual Studio usa Ctrl + T y escribe el nombre de la clase o del método, por ejemplo `RegistrarAsync`.

## El recorrido de una venta: la forma más fácil de explicarlo

Todo el sistema sigue el mismo orden de capas:

```
Pantalla  →  Controlador  →  Servicio  →  Base de datos
(muestra)    (recibe)        (decide)     (protege)
```

Para explicarlo, sigue una venta desde el botón hasta PostgreSQL:

| # | Qué pasa | Dónde verlo |
| --- | --- | --- |
| 1 | El vendedor pulsa «Confirmar venta» y el navegador envía el pedido. | [wwwroot/js/ventas.js](../wwwroot/js/ventas.js#L221): `post('/api/ventas', ...)` |
| 2 | El controlador lo recibe, toma el vendedor de la sesión y llama al servicio. No tiene SQL. | [Controllers/VentasController.cs](../Controllers/VentasController.cs#L41): `Registrar` |
| 3 | El servicio abre una transacción y descuenta el stock solo si alcanza. | [Servicios/ServicioVentas.cs](../Servicios/ServicioVentas.cs#L73): `RegistrarAsync`, y la [línea 90](../Servicios/ServicioVentas.cs#L90): `where ... stock >= @cantidad` |
| 4 | Si un producto no alcanza, deshace todo; si todo alcanza, confirma. | [ServicioVentas.cs línea 106](../Servicios/ServicioVentas.cs#L106): `RollbackAsync`, y la [línea 153](../Servicios/ServicioVentas.cs#L153): `CommitAsync` |
| 5 | La base de datos es la última barrera: no acepta stock negativo ni ventas duplicadas. | [Datos/esquema.sql](../Datos/esquema.sql#L40): `check (stock >= 0)`, y la [línea 65](../Datos/esquema.sql#L65): `solicitud_id ... unique` |

Después de la venta, los tres temas que siempre preguntan:

- **Edición simultánea:** [ServicioCatalogo.cs línea 98](../Servicios/ServicioCatalogo.cs#L98). `where version = @version`: si otro guardó antes, la versión ya no coincide y se avisa en vez de sobrescribir.
- **Conceptos de la materia:** [Models/Venta.cs](../Models/Venta.cs#L29) (encapsulamiento con `AgregarLinea`), [Servicios/Contratos.cs](../Servicios/Contratos.cs) (abstracción con interfaces) y [Controllers/CatalogoControllerBase.cs](../Controllers/CatalogoControllerBase.cs) (herencia).
- **La prueba estrella:** [VentasPruebas.cs línea 81](../pruebas/Nova.Pruebas/VentasPruebas.cs#L81). CP-05: 20 vendedores compran la última unidad y solo uno lo logra.

### Cómo recorrerlo en Visual Studio

1. Abre `Nova.slnx`.
2. Ctrl + T y escribe el nombre del método, por ejemplo `RegistrarAsync`.
3. F12 sobre una llamada para ir a donde está definida; Shift + F12 para ver quién la usa.
4. Pon un punto de interrupción (F9) en `ServicioVentas.cs` línea 90, presiona F5, haz una venta y avanza con F10. Ver el código detenerse en cada paso es la mejor forma de entenderlo.

Para explicarlo al grupo: haz una venta en vivo con el punto de interrupción puesto y recorre las cinco paradas. Luego muestra el conflicto de edición y corre las pruebas.

## Mapa del código: si te preguntan esto, abre aquí

| Pregunta | Archivo | Qué mostrar |
| --- | --- | --- |
| ¿Dónde se registra la venta? | [Servicios/ServicioVentas.cs](../Servicios/ServicioVentas.cs#L73) | `RegistrarAsync`: abre la transacción, descuenta, guarda cabecera y detalle y confirma. |
| ¿Cómo evitan vender sin stock? | [Servicios/ServicioVentas.cs](../Servicios/ServicioVentas.cs#L88) | `update productos ... where stock >= @cantidad`. Si no actualiza ninguna fila, se hace `RollbackAsync`. |
| ¿Y si la aplicación falla? | [Datos/esquema.sql](../Datos/esquema.sql#L40) | `check (stock >= 0)`: la base rechaza un stock negativo. |
| ¿Cómo no se duplica una venta al reintentar? | [Datos/esquema.sql](../Datos/esquema.sql#L65) | `solicitud_id uuid not null unique`. |
| ¿Cómo detectan la edición simultánea? | [Servicios/ServicioCatalogo.cs](../Servicios/ServicioCatalogo.cs#L98) | `where id = @id and version = @version`. Si no coincide, responde `CONFLICTO_VERSION`. |
| ¿Dónde está el encapsulamiento? | [Models/Venta.cs](../Models/Venta.cs) | La lista `lineas` es privada; solo se agrega con `AgregarLinea`, que valida. |
| ¿Dónde está la abstracción? | [Servicios/Contratos.cs](../Servicios/Contratos.cs) | Interfaces como `IServicioVentas`. El controlador no sabe que existe PostgreSQL. |
| ¿Dónde está la herencia? | [Controllers/CatalogoControllerBase.cs](../Controllers/CatalogoControllerBase.cs) | Los controladores heredan de esta clase, que maneja los errores en un solo lugar. |
| ¿Qué hace un controlador? | [Controllers/VentasController.cs](../Controllers/VentasController.cs#L41) | Recibe la venta, toma el vendedor de la sesión y llama al servicio. No tiene SQL. |
| ¿Dónde está la vista? | [Pages/Ventas.cshtml](../Pages/Ventas.cshtml) y [wwwroot/js/ventas.js](../wwwroot/js/ventas.js) | La pantalla de venta y los eventos de los botones. |
| ¿Dónde se arma todo? | [Program.cs](../Program.cs) | Registro de servicios (inyección de dependencias), sesión y límite de solicitudes. |
| ¿Cómo cierran la sesión inactiva? | [Infrastructure/NovaSessionPolicy.cs](../Infrastructure/NovaSessionPolicy.cs) | Aviso a los 120 s, cierre a los 180 s, máximo 60 min. |
| ¿Cómo frenan ataques al login? | [Infrastructure/LimitesSolicitudes.cs](../Infrastructure/LimitesSolicitudes.cs) | 5 intentos por minuto en el login y 300 solicitudes por minuto por usuario. |
| ¿Dónde están las pruebas? | [pruebas/Nova.Pruebas/VentasPruebas.cs](../pruebas/Nova.Pruebas/VentasPruebas.cs#L81) | CP-05: 20 vendedores, solo uno vende. |

Las capas siempre siguen este orden: pantalla (`Pages`, `wwwroot/js`) → controlador (`Controllers`) → servicio (`Servicios`) → base de datos (`Datos/esquema.sql`). Si no sabes dónde está algo, empieza por el controlador y sigue la llamada.

## Qué debe dominar cada uno

| Integrante | Tema | Lee en el informe | Abre en el código |
| --- | --- | --- | --- |
| Fernando Ordoñez (expone) | Arquitectura, MVC, clases y defensa | Secciones 3, 7 y 9 | `Program.cs`, `Contratos.cs`, `CatalogoControllerBase.cs` |
| Nathalia Jaramillo | Diagnóstico, causas y prioridades | Sección 1 | No necesita código; usar el ejemplo de 5 unidades vendidas como 4 y 3 |
| Harry Álvarez | Comparación tecnológica y PostgreSQL | Sección 4 | `Datos/esquema.sql` (CHECK, UNIQUE, version) |
| Anthony Zúñiga | Modelo de datos, transacción y prueba de 20 vendedores | 3.7, 5.2 y CP-05 | `ServicioVentas.cs` (`RegistrarAsync`), `VentasPruebas.cs` |
| Miryam Castillo | Pantalla de venta, comprobante y usabilidad | 5.1 y 5.4 | `Pages/Ventas.cshtml`, `wwwroot/js/ventas.js` |
| David Sánchez | Edición simultánea, sesión, límite de solicitudes y pruebas | 5.5 a 5.7 y 6 | `ServicioCatalogo.cs` (`EditarAsync`), `NovaSessionPolicy.cs`, `LimitesSolicitudes.cs` |

## Tres frases que todos debemos poder decir

- La regla de la venta vive en la base de datos y en el servidor, no en la pantalla. La pantalla solo ayuda.
- Si veinte vendedores compran la última unidad, PostgreSQL bloquea la fila: uno vende y los otros 19 reciben "stock insuficiente". Lo prueba CP-05.
- MVC y las interfaces nos dejan cambiar una parte sin romper otras, y la misma API sirve para una futura app móvil.

## Antes de la sustentación

- Cada uno corre la aplicación una vez y hace una venta.
- Cada uno corre `dotnet test pruebas/Nova.Pruebas` y ve las 14 pruebas aprobadas.
- Para probar las imágenes: entrar como administrador, abrir Productos, editar un producto y subir su foto desde `documentación/imagenes_productos/` (el archivo se llama como el SKU, por ejemplo `NOVA-LAP-003.jpg`).
- Leer la [Guía de defensa](Guia_de_defensa.md): trae la demostración paso a paso y las respuestas a las preguntas del caso.

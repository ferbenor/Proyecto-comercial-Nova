# Guía técnica de Comercial Nova

## 1. Arquitectura

Cliente-servidor en tres capas dentro de una sola aplicación ASP.NET Core:

```
Navegador (HTML + JS)  --HTTP/JSON-->  Controlador MVC  -->  Servicio (interfaz)  -->  PostgreSQL
     Vista                                  Controlador          Modelo / reglas          Datos
```

| Capa | Archivos | Responsabilidad |
| --- | --- | --- |
| Vista | `Pages/*.cshtml`, `Views/`, `wwwroot/js` | Mostrar datos y capturar acciones. No decide si hay stock. |
| Controlador | `Controllers/*.cs` | Recibir la solicitud, validar formato, verificar rol y llamar al servicio. |
| Modelo | `Models/Producto.cs`, `Models/Venta.cs` | Reglas del dominio: estado del inventario, `PuedeVender`, total de la venta. |
| Servicios | `Servicios/Contratos.cs` y `Servicio*.cs` | Casos de uso: registrar venta, editar producto, autenticar. |
| Datos | `Datos/esquema.sql`, `InicializadorBaseDatos.cs` | Tablas, restricciones y transacciones en PostgreSQL. |

Los controladores dependen de interfaces (`IServicioVentas`, `IServicioCatalogo`, etc.), registradas en `Program.cs`. Esto permite cambiar la implementación (por ejemplo, otra base de datos) sin tocar controladores ni vistas.

## 2. Modelo de datos

`usuarios`, `marcas`, `categorias`, `productos`, `clientes`, `ventas` (cabecera), `detalles_ventas` (detalle) y `movimientos_stock` (kardex). Todas las tablas y columnas tienen comentario en la base (`\d+ productos` en psql).

Restricciones clave:

- `productos.stock integer check (stock >= 0)`: la base no acepta existencias negativas.
- `productos.version`: número de versión para la edición concurrente.
- `ventas.solicitud_id unique`: un reintento de la misma venta no la duplica.
- `detalles_ventas unique (venta_id, producto_id)`.

## 3. Cómo se resuelve cada problema del caso

| Problema | Solución en el prototipo | Dónde |
| --- | --- | --- |
| 1. Ventas sin stock | `UPDATE productos SET stock = stock - @cantidad WHERE id = @id AND stock >= @cantidad` dentro de una transacción. Si una línea falla se revierte toda la venta. | `ServicioVentas.RegistrarAsync` |
| 2. Edición simultánea | Concurrencia optimista: `UPDATE ... WHERE id = @id AND version = @version`. Si otro guardó antes, responde 409 y no sobrescribe. | `ServicioCatalogo.EditarAsync`, `producto-form.js` |
| 3. Cambios que rompen otras partes | Capas separadas, interfaces y 14 pruebas automatizadas que se corren antes de cada cambio. | `Servicios/`, `pruebas/` |
| 4. Interfaz complicada | Venta en una sola pantalla: búsqueda, carrito, cliente y confirmación. | `Pages/Ventas.cshtml` |
| 5. Código difícil de entender | Nombres en español, controladores delgados, SQL en un archivo, esta guía y el README. | Todo el proyecto |
| 6. Acceso móvil futuro | API JSON independiente de la vista y diseño responsive. Una app móvil reutiliza la API y los servicios. | `Controllers/`, CSS |

## 4. Recorrido de una venta

1. El vendedor busca productos (`GET /api/ventas/productos`) y arma el carrito.
2. Valida el pedido (`POST /api/ventas/validar`): informa stock insuficiente sin escribir nada.
3. Confirma (`POST /api/ventas`) con un UUID de operación y el token antifalsificación.
4. El controlador toma el vendedor de la sesión (nunca del navegador) y llama a `IServicioVentas`.
5. El servicio abre una transacción, descuenta cada producto en orden de id, crea la cabecera, el detalle y los movimientos, y confirma.
6. Si cualquier línea no tiene stock: `ROLLBACK`, respuesta 409 con el producto y la cantidad disponible.
7. Si se confirma, la pantalla vacía el pedido y abre el comprobante (`GET /api/ventas/{id}/comprobante`) con número, fecha, vendedor, cliente, detalle y total. Desde ahí se imprime; al cerrarlo («Nueva venta», Enter o Esc) la pantalla queda lista para la siguiente venta.

## 5. Control de sesión

Las computadoras de la tienda se comparten, así que la sesión no puede quedar abierta indefinidamente.

- Después de 2 minutos sin actividad aparece el aviso «¿Aún sigues allí?». Si nadie responde en 1 minuto más, la sesión se cierra.
- Una sesión dura como máximo 60 minutos, aunque se use todo el tiempo.
- En cada solicitud el servidor verifica que el usuario siga activo y con el mismo rol. Si el administrador desactiva a un vendedor, este queda fuera en su siguiente acción.

Implementación: `Infrastructure/NovaSessionPolicy.cs` (servidor) y el diálogo `workspace-idle` del layout `_WorkspaceLayout.cshtml` (navegador). La actividad se informa con `POST /api/sesion/actividad`.

### Límite de solicitudes

`Infrastructure/LimitesSolicitudes.cs` usa el limitador de ASP.NET Core (`AddRateLimiter`) con ventanas fijas de un minuto:

| Qué se protege | Límite | Clave del conteo |
| --- | --- | --- |
| `POST /Login` | 5 intentos por minuto | IP + correo escrito |
| Cualquier solicitud con sesión | 300 por minuto | Id del usuario |
| Cualquier solicitud sin sesión | 100 por minuto | IP |

- Se cuenta por usuario y no por IP porque en el local todos los equipos comparten la IP pública.
- Al superar el límite la API responde `429` con `Retry-After` y `{ "title": "...", "code": "DEMASIADAS_SOLICITUDES" }`. El formulario de login redirige a `/Login?espera=N`, que muestra el aviso «Demasiados intentos».
- Los archivos estáticos (`wwwroot`) no cuentan, porque `UseStaticFiles` responde antes del limitador.
- El sitio publicado está detrás del proxy de Cloudflare. `Infrastructure/ProxyCloudflare.cs` toma la IP del visitante del encabezado `CF-Connecting-IP`, pero solo si la conexión viene de una red de Cloudflare; desde otra IP ese encabezado se ignora y no se puede falsificar.

## 6. Pruebas

`dotnet test pruebas/Nova.Pruebas` (base `nova_pruebas`, se recrea en cada corrida).

| Caso | Escenario | Resultado esperado | Estado |
| --- | --- | --- | --- |
| CP-01 | Venta con dos productos válidos | Cabecera, 2 detalles, 2 movimientos, stock descontado | Aprobado |
| CP-02 | Dos líneas, una sin stock | 409, ningún stock cambia, no se crea venta | Aprobado |
| CP-03 | Cantidad 0 | Rechazo en validación y en el modelo | Aprobado |
| CP-04 | Producto inexistente | 400, sin cambios | Aprobado |
| CP-05 | 20 vendedores, stock 1, al mismo tiempo | 1 aprobada, 19 rechazadas, stock 0 | Aprobado |
| CP-06 | Stock 5, ventas de 4 y 3 simultáneas | Solo una se confirma | Aprobado |
| CP-07 | Reintento con el mismo UUID | Misma venta, sin doble descuento | Aprobado |
| CP-08 | Prevalidación con stock insuficiente | Error informado, sin escritura | Aprobado |
| CP-09 | Dos empleados editan el mismo producto | El segundo recibe 409 CONFLICTO_VERSION | Aprobado |
| CP-10 | Entrada de stock | Suma y registra movimiento | Aprobado |
| CP-11 | UPDATE directo que deja stock negativo | La base lo rechaza | Aprobado |
| CP-12 | Estado del producto según stock | disponible / bajo / agotado / inactivo | Aprobado |
| CP-13 | Login | Clave con hash; clave incorrecta rechazada | Aprobado |
| CP-14 | Comprobante de venta | Detalle y total correctos; otro vendedor no lo ve | Aprobado |

Resultado registrado el 28/11/2026: 14 aprobadas, 0 fallidas. La prueba de concurrencia se repitió 5 veces con el mismo resultado.

También se verificó en el navegador: login por rol, venta de la última unidad desde la pantalla de ventas, panel administrativo y catálogo.

## 7. API

Todas requieren sesión. Las operaciones POST/PATCH requieren el encabezado `RequestVerificationToken`.

| Método | Ruta | Rol |
| --- | --- | --- |
| GET | `/api/productos`, `/api/productos/{id}`, `/api/productos/kpi`, `/api/productos/filtros` | Todos |
| POST | `/api/productos` | admin |
| PATCH | `/api/productos/{id}` (incluye `version`) | admin |
| POST | `/api/productos/{id}/stock` | admin |
| GET | `/api/productos/{id}/trazabilidad` | admin |
| POST | `/api/productos/imagen` | admin |
| GET | `/api/ventas/productos`, `/api/ventas/clientes` | Todos |
| POST | `/api/ventas/validar`, `/api/ventas` | Todos |
| GET | `/api/ventas/{id}/comprobante` | Vendedor de la venta o admin |
| GET | `/api/dashboard`, `/api/dashboard/ventas/{id}` | admin |
| GET/POST/PATCH | `/api/vendedores/...` | admin |
| GET/POST | `/api/sesion`, `/api/sesion/actividad` | Todos |

Ejemplos listos para ejecutar en `Comercial_Nova.postman_collection.json` (misma carpeta).

Errores: `{ "title": "mensaje", "code": "CODIGO" }`. Códigos principales: `INSUFFICIENT_STOCK` (409), `CONFLICTO_VERSION` (409), `INVALID_REFERENCE` (400), `REQUEST_ID_REUSED` (409).

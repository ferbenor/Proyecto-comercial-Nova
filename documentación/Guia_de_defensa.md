# Guía para la defensa de Comercial Nova

Guion de apoyo para la sustentación del proyecto final. Se basa en el caso de estudio (problemas, rúbrica y preguntas de defensa) y en el prototipo actual: ASP.NET Core 10 MVC con PostgreSQL local. Todo lo que se menciona aquí está implementado y probado; las evidencias están en la carpeta `evidencias/` de la entrega y en el informe.

## Idea central

Comercial Nova necesita crecer sin perder el control de sus ventas y su inventario. Por eso priorizamos dos cosas: que nunca se venda algo que no existe y que dos empleados no se pisen los cambios. La regla de la venta vive en el servidor y en la base de datos, no en la pantalla. La separación en capas (MVC, servicios con interfaces y base de datos) hace que el sistema se entienda y se pueda cambiar sin romper otras partes, y las pruebas automatizadas lo comprueban.

La interfaz es importante, pero no es el centro de la defensa. El peso está en el recorrido de los datos, la integridad del inventario, las pruebas y las decisiones que tomamos.

## Guion de la exposición (una persona, 10 diapositivas, 10 minutos)

Expone una sola persona. Los demás integrantes responden las preguntas de su tema (ver la tabla de la sección 8 del informe y la [Guía del equipo](Guia_del_equipo.md)). Las diapositivas siguen el archivo `Prompt_Canva_presentacion.txt` de la entrega.

| Diap. | Tiempo | Qué decir | Qué mostrar |
| --- | --- | --- | --- |
| 1. Portada | 0:00 a 0:20 | Quiénes somos y qué vamos a mostrar. | Portada. |
| 2. El problema | 0:20 a 1:10 | Los seis problemas. Los críticos son vender sin stock y la edición simultánea, porque afectan dinero e inventario. Ejemplo de 5 unidades vendidas como 4 y 3. | Diapositiva. |
| 3. Diagnóstico | 1:10 a 2:00 | La causa no es un solo error: se revisa y descuenta en pasos separados, no hay versiones y el código no tiene capas ni pruebas. | Tabla de causas. |
| 4. Arquitectura | 2:00 a 2:50 | Cliente-servidor con MVC. La pantalla nunca decide el stock: lo decide el servidor y la base. | Diagrama de arquitectura. |
| 5. Conceptos | 2:50 a 3:40 | Abstracción con interfaces, encapsulamiento en `Venta`, herencia de controladores, polimorfismo en imágenes. | Diagrama de clases. |
| 6. Tecnologías | 3:40 a 4:30 | Por qué C# con ASP.NET Core MVC frente a Python con Flask, y por qué PostgreSQL. | Tabla comparativa. |
| 7. Protección de la venta | 4:30 a 5:20 | Transacción y `UPDATE ... WHERE stock >= cantidad`; si algo falla se revierte todo. Versión para la edición. | Captura de venta rechazada. |
| 8. Demostración | 5:20 a 8:00 | Demo en vivo: venta inválida, venta válida con comprobante y conflicto de edición (pasos 1 a 6 de la tabla de abajo). | Aplicación en el navegador. |
| 9. Pruebas y seguridad | 8:00 a 9:10 | 14 de 14 pruebas; correr CP-05 en vivo (20 vendedores, uno vende). Sesión por inactividad y límite de intentos de login. | Consola con `dotnet test`. |
| 10. Cierre | 9:10 a 10:00 | Ventajas, limitaciones y la app móvil como siguiente paso con la misma API. | Diapositiva final. |

Si la demostración en vivo falla, se usan las capturas de `evidencias/` y se sigue con el guion.

## Preparación antes de exponer

1. Tener PostgreSQL 16 encendido y la clave en `appsettings.Local.json`.
2. Si se quiere empezar con datos limpios, borrar la base `nova`. La aplicación la crea de nuevo con los datos de demostración al iniciar.
3. Iniciar la aplicación y abrir `http://localhost:5180`:

```powershell
.\iniciar.cmd
```

Alternativa sin limpiar la compilación:

```powershell
dotnet run --project Nova.csproj
```

4. Cuentas de demostración:

| Rol | Correo | Clave |
| --- | --- | --- |
| Administrador | admin@nova.local | Admin2026 |
| Vendedor | ana.torres@nova.local | Vende2026 |
| Vendedor | luis.mendoza@nova.local | Vende2026 |

5. Tener a mano las capturas de `evidencias/` por si falla algo en vivo.
6. Recordar que la sesión muestra un aviso a los 2 minutos sin actividad. Durante explicaciones largas hay que responder "Sí, continuar" o mover el mouse.

## Demostración paso a paso

| Paso | Acción | Qué demuestra |
| --- | --- | --- |
| 1 | Entrar como vendedor. El sistema abre directamente la pantalla de ventas. | Roles: el vendedor no ve el panel ni la administración. |
| 2 | Buscar un producto, agregarlo al carrito y pulsar Validar pedido. | El servidor consulta precios y existencias reales sin escribir nada. |
| 3 | Agregar más unidades de las que hay (con la base recién creada, la laptop ThinkPad tiene 1 en stock) y validar. | Operación inválida: el sistema rechaza el pedido e indica cuántas unidades hay. No se descuenta nada. |
| 4 | Corregir la cantidad, validar y confirmar la venta. | Operación válida: se abre el comprobante con número, fecha, vendedor, cliente, detalle y total. |
| 5 | Pulsar Imprimir y luego Nueva venta. | El comprobante sale limpio en papel y la pantalla queda lista para la siguiente venta. |
| 6 | Entrar como administrador en otra ventana. Abrir el mismo producto para editar en dos pestañas, guardar en una y luego en la otra. | Edición simultánea: la segunda recibe el aviso de que otro empleado ya cambió el producto. No se pierde el primer cambio. |
| 7 | Ver la trazabilidad del producto vendido. | Cada venta y cada entrada de stock queda registrada con quién la hizo. |
| 8 | Dejar la pantalla quieta 2 minutos (o mostrar la captura). | Control de sesión: aviso de inactividad y cierre automático. |
| 9 | Correr la prueba de concurrencia en vivo. | 20 vendedores al mismo tiempo, solo uno vende. |

Comando para el paso 9:

```powershell
dotnet test pruebas/Nova.Pruebas --filter "DisplayName~CP-05"
```

Para correr todas las pruebas:

```powershell
dotnet test pruebas/Nova.Pruebas
```

### Demostración de la API con Postman (opcional)

La colección `documentación/Comercial_Nova.postman_collection.json` tiene 30 solicitudes en seis carpetas: sesión, ventas, productos, panel, vendedores y cierre de sesión. Se importa en Postman y se ejecutan las carpetas en orden. La carpeta 1 inicia sesión y guarda el token antifalsificación automáticamente.

Sirve para mostrar lo que no se ve en la pantalla:

- Una venta sin stock responde 409 y no cambia nada.
- Reenviar la misma venta con el mismo identificador devuelve la misma venta y no descuenta dos veces.
- Una solicitud sin token antifalsificación se rechaza.
- Editar un producto con una versión vieja responde 409 `CONFLICTO_VERSION`.

Ojo: las ventas, ediciones y altas de la colección escriben en la base `nova`.

## Cómo explicar el código sin leer archivos completos

- `Models/Venta.cs`: la venta guarda sus líneas en una lista privada. Solo se agregan con `AgregarLinea`, que valida cantidad y productos repetidos. Es el ejemplo de encapsulamiento.
- `Servicios/Contratos.cs`: interfaces como `IServicioVentas`. Los controladores dependen de ellas y no de la base de datos. Es el ejemplo de abstracción.
- `Controllers/VentasController.cs`: recibe la solicitud, toma el vendedor de la sesión (nunca del navegador) y llama al servicio. No tiene SQL.
- `Servicios/ServicioVentas.cs`, método `RegistrarAsync`: abre la transacción y descuenta cada producto con `UPDATE ... WHERE stock >= cantidad`. Si una línea falla, revierte todo.
- `Servicios/ServicioCatalogo.cs`, método `EditarAsync`: guarda solo si la versión no cambió (`WHERE version = @version`).
- `Datos/esquema.sql`: tablas en español, `CHECK (stock >= 0)` y `solicitud_id` único.
- `pruebas/Nova.Pruebas`: las 14 pruebas contra una base PostgreSQL real.

## Respuestas a las cuatro preguntas del caso

### 1. ¿Qué pasa si 20 vendedores intentan vender la última unidad al mismo tiempo?

Solo uno vende. La pantalla puede mostrar que hay una unidad a los 20, pero la decisión final no la toma la pantalla, la toma PostgreSQL. Cada venta descuenta con `UPDATE productos SET stock = stock - cantidad WHERE id = ... AND stock >= cantidad`. PostgreSQL bloquea la fila mientras la actualiza, así que el primero que llega descuenta y los otros 19 ya encuentran stock 0, la condición no se cumple y su venta se revierte completa.

Además la tabla tiene `CHECK (stock >= 0)`, así que aunque alguien se saltara la aplicación la base no acepta stock negativo.

Lo comprobamos con la prueba CP-05: lanza 20 ventas en hilos que salen al mismo tiempo sobre un producto con stock 1. Resultado: 1 aprobada, 19 rechazadas y stock final 0. La repetimos cinco veces con el mismo resultado. La podemos correr en vivo.

### 2. ¿Por qué MVC y qué pasaría sin él?

MVC separa lo que se muestra (vista), lo que recibe las solicitudes (controlador) y las reglas y datos (modelo). En el proyecto se ve en carpetas: `Pages` y `Views` para las pantallas, `Controllers` para la API y `Models` con `Servicios` para las reglas.

Esa separación ataca dos problemas del caso: los cambios que rompen otras partes y el código difícil de entender. Si mañana cambia la pantalla de ventas, no se toca la regla del stock. Y si la empresa cambiara de motor de base de datos o de servidor, solo se reescriben los servicios; las pantallas dependen de interfaces y no de la base.

Sin MVC se podría hacer funcionar, pero lo normal es terminar con HTML, permisos, SQL y reglas mezclados en el mismo archivo. Un cambio pequeño obliga a revisar todo y es fácil romper algo sin darse cuenta. MVC por sí solo no evita la sobreventa; eso lo resuelve la transacción. Lo que da es orden para mantener el sistema.

### 3. Si el presupuesto se reduce a la mitad, ¿qué mantienen?

Mantenemos lo que protege el negocio: inicio de sesión con roles, catálogo, venta con control de stock, edición con control de versiones y las pruebas automatizadas. Eso no se recorta porque es justo lo que el caso pide resolver.

Lo que se pospone: la aplicación móvil nativa, reportes avanzados, animaciones y contenido accesorio como la página de historia.

La tecnología elegida ya ayuda con el costo: .NET y PostgreSQL son gratuitos, no hay licencias, y todo corre en un solo servidor. Igual hay costos de hosting y de mantenimiento, que dependen de cuántos usuarios y ventas tenga la empresa.

### 4. Si luego quieren una aplicación móvil, ¿qué se reutiliza?

Se reutiliza casi todo lo que está detrás de la pantalla: la base de datos, los servicios con las reglas (la venta, el control de stock y de versiones) y la API JSON que ya usan las pantallas web. La aplicación móvil llamaría a las mismas rutas, por ejemplo `POST /api/ventas`.

Lo que hay que hacer nuevo es la interfaz móvil y el inicio de sesión: hoy la web usa cookie y token antifalsificación, y una app móvil normalmente usa un token de acceso. Mientras tanto, la web es responsive y ya se puede usar desde el navegador del celular.

## Otras preguntas probables

| Pregunta | Respuesta |
| --- | --- |
| ¿Qué pasa si dos administradores editan el mismo producto? | El segundo recibe un aviso de conflicto y debe recargar. No se pierde el cambio del primero. Es concurrencia optimista con la columna `version` (prueba CP-09). |
| ¿Por qué el total no viene del navegador? | Porque el navegador se puede manipular. El servidor toma los precios de la base y calcula el total. El navegador solo envía productos y cantidades. |
| ¿Qué pasa si se cae la red justo después de confirmar? | El pedido guarda un identificador único. Al reintentar, el servidor reconoce la venta y devuelve la misma sin descontar otra vez (prueba CP-07). |
| ¿Por qué PostgreSQL? | Tiene transacciones y bloqueo de filas, así dos ventas no descuentan la misma unidad; las restricciones CHECK impiden stock negativo; es gratuito y al estar en un servidor propio los datos quedan bajo control de la empresa, sin depender de un servicio externo. |
| ¿Cómo evitan que adivinen contraseñas o saturen el servidor? | Con el limitador de solicitudes de ASP.NET Core: 5 intentos de inicio de sesión por minuto por IP y correo, y 300 solicitudes por minuto por usuario. Al pasarse, el servidor responde 429 y pide esperar. Se puede mostrar con siete intentos fallidos seguidos. |
| ¿El comprobante es una factura? | No. Es un comprobante interno de la venta. La facturación electrónica del SRI queda fuera del alcance del prototipo. |
| ¿Qué pasa si un vendedor deja la sesión abierta? | A los 2 minutos sin actividad aparece un aviso y al minuto siguiente se cierra la sesión. Si el administrador lo desactiva, queda fuera en su siguiente clic. |
| ¿Cómo guardan las claves? | Con hash PBKDF2, nunca en texto plano (prueba CP-13). |
| ¿Ya probaron todo? | Hay 14 pruebas automatizadas aprobadas contra PostgreSQL real, la colección de Postman con 30 solicitudes verificadas y revisión en el navegador. Las capturas están en `evidencias/`. |

## Evidencias disponibles

| Evidencia | Dónde |
| --- | --- |
| Venta inválida por falta de stock | `evidencias/fig_venta_invalida.jpg` |
| Venta válida con comprobante | `evidencias/fig_comprobante.jpg` |
| Conflicto de edición | `evidencias/fig_conflicto_edicion.jpg` |
| Panel del administrador | `evidencias/fig_panel_administrativo.jpg` |
| Aviso de inactividad | `evidencias/fig_aviso_inactividad.jpg` |
| Resultado de las pruebas | `evidencias/resultado_pruebas.txt` e informe, sección 6 |
| Arquitectura, clases y modelo de datos | `evidencias/fig_arquitectura.png`, `evidencias/fig_diagrama_clases.png`, `evidencias/fig_modelo_datos.png` |

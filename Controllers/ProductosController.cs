using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Nova.Dtos;
using Nova.Servicios;

namespace Nova.Controllers;

// Controlador delgado: recibe la solicitud, valida el formato y delega en IServicioCatalogo.
[Route("api/productos")]
public sealed class ProductosController(IServicioCatalogo catalogo) : CatalogoControllerBase
{
    [HttpGet]
    public Task<IActionResult> Listar([FromQuery] string? buscar, [FromQuery] long? marca,
        [FromQuery] long? categoria, [FromQuery] string? estado, [FromQuery] int pagina = 1,
        [FromQuery] int tamano = 10, CancellationToken ct = default) => ConsultarAsync(async () =>
    {
        if (pagina < 1 || tamano is < 1 or > 100 || buscar?.Length > 120
            || (estado is not null and not "" and not "disponible" and not "bajo" and not "agotado" and not "inactivo"))
            return BadRequest(new { title = "Revisa los filtros o la paginación." });
        var productos = await catalogo.ProductosAsync(marca, categoria, buscar, null, ct);
        var filtrados = productos.Where(p => string.IsNullOrEmpty(estado) || p.Estado == estado).ToList();
        return Ok(new
        {
            total = filtrados.Count, pagina, tamano,
            items = filtrados.Skip((int)Math.Min((long)(pagina - 1) * tamano, int.MaxValue)).Take(tamano).Select(ProductoDto.DesdeModelo)
        });
    });

    [HttpGet("{id:long}")]
    public Task<IActionResult> Obtener(long id, CancellationToken ct) => ConsultarAsync(async () =>
    {
        var producto = (await catalogo.ProductosAsync(null, null, null, id, ct)).SingleOrDefault();
        return producto is null ? NotFound(new { title = "El producto no existe." }) : Ok(ProductoDto.DesdeModelo(producto));
    });

    [HttpGet("kpi")]
    public Task<IActionResult> Kpi(CancellationToken ct) => ConsultarAsync(async () =>
    {
        var activos = (await catalogo.ProductosAsync(null, null, null, null, ct)).Where(p => p.Activo).ToList();
        return Ok(new ProductosKpiDto(activos.Count, activos.Count(p => p.Estado == "disponible"),
            activos.Count(p => p.Estado == "bajo"), activos.Count(p => p.Estado == "agotado")));
    });

    [HttpGet("filtros")]
    public Task<IActionResult> Filtros(CancellationToken ct, [FromQuery] bool activos = false) => ConsultarAsync(async () =>
        Ok(new { marcas = await catalogo.MarcasAsync(activos, ct), categorias = await catalogo.CategoriasAsync(activos, ct) }));

    [HttpPost, Authorize(Roles = "admin"), ValidateAntiForgeryToken]
    public Task<IActionResult> Crear([FromBody] CrearProductoInput input, CancellationToken ct) => ConsultarAsync(async () =>
    {
        var id = await catalogo.CrearAsync(input, ct);
        return Created($"/api/productos/{id}", new { id });
    });

    [HttpPatch("{id:long}"), Authorize(Roles = "admin"), ValidateAntiForgeryToken]
    public Task<IActionResult> Editar(long id, [FromBody] CrearProductoInput input, CancellationToken ct) => ConsultarAsync(async () =>
    {
        if (id <= 0) return BadRequest(new { title = "El identificador del producto no es válido." });
        var version = await catalogo.EditarAsync(id, input, ct);
        return Ok(new { id, version });
    });

    [HttpPost("{id:long}/stock"), Authorize(Roles = "admin"), ValidateAntiForgeryToken]
    public Task<IActionResult> AgregarStock(long id, [FromBody] StockEntradaInput input, CancellationToken ct) => ConsultarAsync(async () =>
    {
        if (id <= 0) return BadRequest(new { title = "El identificador del producto no es válido." });
        if (!StockEntradaInput.Motivos.Contains(input.Motivo))
            return BadRequest(new { title = "Selecciona un motivo de ingreso válido." });
        var stock = await catalogo.AgregarStockAsync(id, input, UsuarioActual, ct);
        return Ok(new { id, stock });
    });

    [HttpGet("{id:long}/trazabilidad"), Authorize(Roles = "admin")]
    public Task<IActionResult> Trazabilidad(long id, [FromQuery] long? antesDe, CancellationToken ct) => ConsultarAsync(async () =>
    {
        if (id <= 0 || antesDe <= 0) return BadRequest(new { title = "El producto o el cursor no son válidos." });
        var producto = await catalogo.ProductoHistorialAsync(id, ct);
        if (producto is null) return NotFound(new { title = "El producto ya no está disponible." });
        var movimientos = await catalogo.MovimientosAsync(id, antesDe, ct);
        return Ok(new
        {
            producto = new { nombre = producto.Nombre, producto.Sku, alta = producto.CreadoEn },
            siguiente = movimientos.Count > 20 ? movimientos[19].Id.ToString() : null,
            items = movimientos.Take(20).Select(m => new
            {
                m.Tipo, m.Fecha, m.Cantidad, m.StockAnterior, m.StockNuevo, m.Motivo, m.Responsable,
                venta = m.VentaId is long ventaId
                    ? new { id = ventaId.ToString(), estado = m.EstadoVenta, vendedor = m.Vendedor, comprador = m.Comprador }
                    : null
            })
        });
    });

    [HttpPost("imagen"), Authorize(Roles = "admin"), ValidateAntiForgeryToken]
    [RequestSizeLimit(6 * 1024 * 1024), RequestFormLimits(MultipartBodyLengthLimit = 6 * 1024 * 1024)]
    public Task<IActionResult> SubirImagen([FromForm] IFormFile archivo, [FromServices] IAlmacenImagenes almacen,
        CancellationToken ct) => ConsultarAsync(async () => StatusCode(201, await almacen.GuardarAsync(archivo, ct)));
}

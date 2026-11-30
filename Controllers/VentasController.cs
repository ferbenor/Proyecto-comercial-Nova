using Microsoft.AspNetCore.Mvc;
using Nova.Dtos;
using Nova.Servicios;

namespace Nova.Controllers;

// API del punto de venta. Los precios y el vendedor nunca se reciben del navegador:
// el precio se toma de la base de datos y el vendedor de la sesion.
[Route("api/ventas")]
public sealed class VentasController(IServicioVentas ventas) : CatalogoControllerBase
{
    [HttpGet("productos")]
    public Task<IActionResult> Productos([FromQuery] string? buscar, [FromQuery] long? categoria,
        [FromQuery] int pagina = 1, CancellationToken ct = default) => ConsultarAsync(async () =>
    {
        if (buscar?.Length > 120 || pagina is < 1 or > 1000000 || categoria is <= 0)
            return BadRequest(new { title = "Revisa la búsqueda, categoría o página." });
        var filas = await ventas.ProductosAsync(buscar, categoria, pagina, ct);
        return Ok(new
        {
            items = filas.Take(ServicioVentas.TamanoPagina).Select(ProductoDto.DesdeModelo),
            pagina, hayMas = filas.Count > ServicioVentas.TamanoPagina
        });
    });

    [HttpGet("clientes")]
    public Task<IActionResult> Clientes([FromQuery] string? buscar, CancellationToken ct) => ConsultarAsync(async () =>
    {
        if (buscar?.Length > 120) return BadRequest(new { title = "La búsqueda admite hasta 120 caracteres." });
        return Ok(await ventas.ClientesAsync(buscar, ct));
    });

    [HttpPost("validar"), ValidateAntiForgeryToken]
    public Task<IActionResult> Validar([FromBody] ValidarVentaInput input, CancellationToken ct) => ConsultarAsync(async () =>
    {
        var resultado = await ventas.ValidarAsync(input, ct);
        return StatusCode(resultado.Valida ? 200 : 409, resultado);
    });

    [HttpPost, ValidateAntiForgeryToken]
    public Task<IActionResult> Registrar([FromBody] RegistrarVentaInput input, CancellationToken ct) => ConsultarAsync(async () =>
    {
        if (input.RequestId == Guid.Empty) return BadRequest(new { title = "Se requiere un UUID de operación válido.", code = "INVALID_SALE" });
        var r = await ventas.RegistrarAsync(input, UsuarioActual, ct);
        return Ok(new { saleId = r.VentaId, total = r.Total, replayed = r.Repetida });
    });

    [HttpGet("{id:long}/comprobante")]
    public Task<IActionResult> Comprobante(long id, CancellationToken ct) => ConsultarAsync(async () =>
    {
        var comprobante = await ventas.ComprobanteAsync(id, UsuarioActual, User.IsInRole("admin"), ct);
        return comprobante is null ? NotFound(new { title = "No se encontró la venta.", code = "NOT_FOUND" }) : Ok(comprobante);
    });
}

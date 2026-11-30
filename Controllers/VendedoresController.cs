using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Nova.Dtos;
using Nova.Servicios;

namespace Nova.Controllers;

// Gestion del personal comercial. Solo administradores activos.
[Authorize(Roles = "admin")]
[Route("api/vendedores")]
public sealed class VendedoresController(IServicioPersonal personal) : CatalogoControllerBase
{
    [HttpGet]
    public Task<IActionResult> Listar(CancellationToken ct) => ConsultarAsync(async () =>
    {
        var items = await personal.ListarAsync(ct);
        var activos = items.Count(x => x.Activo);
        return Ok(new
        {
            total = items.Count, activos, inactivos = items.Count - activos,
            items = items.Select(x => new { x.Id, x.Nombre, x.Apellido, x.Email, x.Role, x.Activo, x.Ventas, x.Total, propio = x.Id == UsuarioActual })
        });
    });

    [HttpGet("{id:guid}")]
    public Task<IActionResult> Detalle(Guid id, CancellationToken ct) => ConsultarAsync(async () =>
    {
        var x = await personal.DetalleAsync(id, ct);
        return x is null ? NotFound() : Ok(new { x.Id, x.Nombre, x.Apellido, x.Email, x.Role, x.Activo, x.Ventas, x.Total, propio = id == UsuarioActual });
    });

    [HttpGet("{id:guid}/comprobantes")]
    public Task<IActionResult> Comprobantes(Guid id, [FromQuery] long? antesDe, CancellationToken ct) => ConsultarAsync(async () =>
    {
        if (antesDe <= 0) return BadRequest(new { title = "El cursor no es válido." });
        var lista = await personal.ComprobantesAsync(id, antesDe, ct);
        return Ok(new
        {
            siguiente = lista.Count > 20 ? lista[19].Id.ToString() : null,
            items = lista.Take(20).Select(x => new { id = x.Id.ToString(), x.Fecha, x.Total })
        });
    });

    [HttpPost("alta"), ValidateAntiForgeryToken]
    public Task<IActionResult> Alta([FromBody] CrearCuentaVendedorInput input, CancellationToken ct) => ConsultarAsync(async () =>
    {
        if (input.OperacionId == Guid.Empty) return BadRequest(new { title = "El identificador de alta no es válido." });
        await personal.CrearCuentaAsync(input, UsuarioActual, ct);
        return StatusCode(201, new { id = input.OperacionId });
    });

    [HttpPatch("{id:guid}/cuenta"), ValidateAntiForgeryToken]
    public Task<IActionResult> EditarCuenta(Guid id, [FromBody] CuentaVendedorInput input, CancellationToken ct) => ConsultarAsync(async () =>
    {
        if (id == UsuarioActual) return CuentaPropia();
        await personal.EditarCuentaAsync(id, input, ct);
        return Ok(new { id });
    });

    [HttpPost("{id:guid}/clave"), ValidateAntiForgeryToken]
    public Task<IActionResult> Clave(Guid id, [FromBody] ClaveVendedorInput input, CancellationToken ct) => ConsultarAsync(async () =>
    {
        if (id == UsuarioActual) return CuentaPropia();
        await personal.CambiarClaveAsync(id, input.Clave, ct);
        return NoContent();
    });

    [HttpPatch("{id:guid}"), ValidateAntiForgeryToken]
    public Task<IActionResult> Editar(Guid id, [FromBody] EditarVendedorInput input, CancellationToken ct) => ConsultarAsync(async () =>
    {
        if (id == UsuarioActual) return CuentaPropia();
        await personal.EditarPerfilAsync(id, input, ct);
        return Ok(new { id });
    });

    private ObjectResult CuentaPropia() => StatusCode(403, new { title = "No puedes modificar tu propia cuenta desde esta pantalla." });
}

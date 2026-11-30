using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Npgsql;
using Nova.Infrastructure;
using Nova.Servicios;

namespace Nova.Controllers;

// Base comun de los controladores de la API. Traduce los errores de negocio y de base de
// datos a respuestas HTTP con un mensaje claro y un codigo estable.
[Authorize]
[ApiController]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public abstract class CatalogoControllerBase : ControllerBase
{
    protected Guid UsuarioActual => User.IdUsuario() ?? throw new OperacionException(401, "SESSION_EXPIRED", "La sesión venció. Inicia sesión nuevamente.");

    protected async Task<IActionResult> ConsultarAsync(Func<Task<IActionResult>> consulta)
    {
        try { return await consulta(); }
        catch (OperacionException ex)
        {
            return StatusCode(ex.Estado, new { title = ex.Message, code = ex.Codigo });
        }
        catch (Exception ex) when (ex is NpgsqlException or JsonException or TimeoutException
            || ex is OperationCanceledException && !HttpContext.RequestAborted.IsCancellationRequested)
        {
            return StatusCode(503, new { title = "La base de datos no está disponible. Inténtalo de nuevo.", code = "UNCONFIRMED" });
        }
    }
}

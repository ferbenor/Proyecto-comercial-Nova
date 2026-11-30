using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Mvc;
using Nova.Infrastructure;
using Nova.Servicios;

namespace Nova.Controllers;

// Datos de la sesion actual y registro de actividad para el aviso de inactividad.
[Route("api/sesion")]
public sealed class SesionController(IServicioPersonal personal) : CatalogoControllerBase
{
    [HttpGet]
    public Task<IActionResult> Obtener(CancellationToken ct) => ConsultarAsync(async () =>
    {
        var perfil = await personal.PerfilActivoAsync(UsuarioActual, ct);
        if (perfil?.Role is not ("admin" or "seller")) return StatusCode(403, new { title = "Tu cuenta no está activa." });
        var auth = await HttpContext.AuthenticateAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        if (auth.Properties is not { } properties || NovaSessionPolicy.IsExpired(properties, DateTimeOffset.UtcNow)) return Unauthorized();
        var vence = properties.ExpiresUtc?.ToUnixTimeSeconds();
        return Ok(new
        {
            nombre = perfil.Nombre, apellido = perfil.Apellido, email = User.FindFirstValue(ClaimTypes.Email),
            rol = perfil.Role, venceEn = vence, tokenVenceEn = vence,
            tokenDuracionSegundos = NovaSessionPolicy.AbsoluteMinutes * 60,
            ultimaActividad = NovaSessionPolicy.LastActivity(properties), ahora = DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
            avisoSegundos = NovaSessionPolicy.WarningSeconds, inactividadSegundos = NovaSessionPolicy.IdleSeconds,
            maximoMinutos = NovaSessionPolicy.AbsoluteMinutes
        });
    });

    [HttpPost("actividad"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Actividad()
    {
        var auth = await HttpContext.AuthenticateAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        if (auth.Principal is null || auth.Properties is not { } properties
            || NovaSessionPolicy.IsExpired(properties, DateTimeOffset.UtcNow)) return Unauthorized();
        NovaSessionPolicy.Touch(properties, DateTimeOffset.UtcNow);
        // La actividad no extiende el limite absoluto de la sesion.
        await HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, auth.Principal, properties);
        return Ok(new
        {
            ultimaActividad = NovaSessionPolicy.LastActivity(properties),
            venceEn = properties.ExpiresUtc?.ToUnixTimeSeconds(), ahora = DateTimeOffset.UtcNow.ToUnixTimeSeconds()
        });
    }
}

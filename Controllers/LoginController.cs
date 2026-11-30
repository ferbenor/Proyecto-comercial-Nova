using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Npgsql;
using Nova.Infrastructure;
using Nova.Models;
using Nova.Servicios;

namespace Nova.Controllers;

[Route("Login")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class LoginController(IServicioAutenticacion autenticacion, ILogger<LoginController> logger) : Controller
{
    [AcceptVerbs("GET", "HEAD")]
    [AcceptVerbs("GET", "HEAD", Route = "/")]
    public IActionResult Index([FromQuery] int? espera)
    {
        if (User.Identity?.IsAuthenticated == true)
            return RedirectToPage(User.IsInRole("admin") ? "/Index" : "/Ventas");
        // espera llega cuando el limitador rechazo demasiados intentos de login
        if (espera is > 0 and <= 3600)
            ViewData["Toast"] = new ToastMessage(ToastStatus.Warning, "Demasiados intentos",
                $"Por seguridad se permiten {LimitesSolicitudes.IntentosLoginPorMinuto} intentos por minuto. Espera {espera} segundos e inténtalo de nuevo.");
        return View(new LoginInput());
    }

    [HttpPost(Name = "SignIn")]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting(LimitesSolicitudes.PoliticaLogin)]
    public async Task<IActionResult> Index(LoginInput input, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            ViewData["Toast"] = new ToastMessage(ToastStatus.Warning,
                "Revisa los campos", "Completa el correo electrónico y la contraseña.");
            return View(input);
        }

        UsuarioSesion? usuario;
        try
        {
            usuario = await autenticacion.ValidarCredencialesAsync(input.Email, input.Password, cancellationToken);
        }
        catch (Exception exception) when (exception is NpgsqlException or TimeoutException
            || (exception is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            logger.LogWarning("No se pudo consultar la base de datos en el login. Tipo de error: {ErrorType}.",
                exception.GetType().Name);
            return ShowError(input, "La base de datos no está disponible en este momento. Inténtalo de nuevo.");
        }

        if (usuario is null)
            return ShowError(input, "Correo o contraseña incorrectos.");
        if (!usuario.Activo)
            return ShowError(input, "Tu cuenta está inactiva. Contacta al administrador.");

        var properties = new AuthenticationProperties
        {
            IsPersistent = input.RememberMe
        };
        var ahora = DateTimeOffset.UtcNow;
        NovaSessionPolicy.Start(properties, ahora.AddMinutes(NovaSessionPolicy.AbsoluteMinutes), ahora);

        const string scheme = CookieAuthenticationDefaults.AuthenticationScheme;
        var identity = new ClaimsIdentity(
            [new Claim(ClaimTypes.NameIdentifier, usuario.Id.ToString()), new Claim(ClaimTypes.Email, usuario.Correo),
                new Claim(ClaimTypes.Role, usuario.Rol)], scheme);
        await HttpContext.SignInAsync(scheme, new ClaimsPrincipal(identity), properties);

        TempData["LoginSuccess"] = true;
        return RedirectToPage(usuario.Rol == "admin" ? "/Index" : "/Ventas");
    }

    [Authorize]
    [HttpPost("Salir", Name = "SignOutNova")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Salir()
    {
        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        TempData.Remove("LoginSuccess");
        return LocalRedirect("~/Login");
    }

    private ViewResult ShowError(LoginInput input, string message)
    {
        ViewData["Toast"] = new ToastMessage(ToastStatus.Error, "No se pudo iniciar sesión", message);
        return View("Index", new LoginInput { Email = input.Email, RememberMe = input.RememberMe });
    }
}

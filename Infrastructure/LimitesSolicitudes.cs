using System.Globalization;
using System.Security.Claims;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.RateLimiting;

namespace Nova.Infrastructure;

// Limites de solicitudes por minuto (rate limiting) para frenar ataques de fuerza bruta
// contra el login y el abuso de la API. Las respuestas rechazadas usan el codigo 429.
public static class LimitesSolicitudes
{
    public const string PoliticaLogin = "login";
    public const int IntentosLoginPorMinuto = 5;
    public const int SolicitudesUsuarioPorMinuto = 300;
    public const int SolicitudesAnonimasPorMinuto = 100;

    public static IServiceCollection AgregarLimitesSolicitudes(this IServiceCollection services) =>
        services.AddRateLimiter(opciones =>
        {
            opciones.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

            // Limite general: se cuenta por usuario con sesion (varios vendedores pueden salir
            // a internet con la misma IP del local); sin sesion se cuenta por direccion IP.
            opciones.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(contexto =>
            {
                var usuario = contexto.User.FindFirstValue(ClaimTypes.NameIdentifier);
                return usuario is not null
                    ? Ventana("usuario:" + usuario, SolicitudesUsuarioPorMinuto)
                    : Ventana("ip:" + DireccionIp(contexto), SolicitudesAnonimasPorMinuto);
            });

            // Login: 5 intentos por minuto para cada combinacion de IP y correo.
            opciones.AddPolicy(PoliticaLogin, contexto =>
                Ventana($"login:{DireccionIp(contexto)}:{CorreoFormulario(contexto)}", IntentosLoginPorMinuto));

            opciones.OnRejected = ResponderRechazoAsync;
        });

    // Debe ir despues de UseAuthentication (para conocer al usuario) y de UseRouting.
    public static IApplicationBuilder UsarLimitesSolicitudes(this IApplicationBuilder app) =>
        app.Use(async (contexto, siguiente) =>
        {
            // El formulario del login se lee antes del limitador para usar el correo en la clave
            if (EsPostLogin(contexto.Request) && contexto.Request.HasFormContentType)
                await contexto.Request.ReadFormAsync(contexto.RequestAborted);
            await siguiente(contexto);
        }).UseRateLimiter();

    private static RateLimitPartition<string> Ventana(string clave, int limite) =>
        RateLimitPartition.GetFixedWindowLimiter(clave, _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = limite,
            Window = TimeSpan.FromMinutes(1),
            QueueLimit = 0,
            AutoReplenishment = true
        });

    private static string DireccionIp(HttpContext contexto) =>
        contexto.Connection.RemoteIpAddress?.ToString() ?? "desconocida";

    private static string CorreoFormulario(HttpContext contexto) =>
        contexto.Features.Get<IFormFeature>()?.Form?["Email"].ToString().Trim().ToLowerInvariant() ?? "";

    private static bool EsPostLogin(HttpRequest solicitud) =>
        HttpMethods.IsPost(solicitud.Method) && solicitud.Path.Equals("/Login", StringComparison.OrdinalIgnoreCase);

    private static async ValueTask ResponderRechazoAsync(OnRejectedContext rechazo, CancellationToken ct)
    {
        var contexto = rechazo.HttpContext;
        var segundos = rechazo.Lease.TryGetMetadata(MetadataName.RetryAfter, out var espera)
            ? Math.Max(1, (int)Math.Ceiling(espera.TotalSeconds))
            : 60;
        contexto.Response.Headers.RetryAfter = segundos.ToString(CultureInfo.InvariantCulture);

        if (EsPostLogin(contexto.Request))
        {
            // El formulario vuelve a la pantalla de login, que muestra el aviso de espera
            contexto.Response.StatusCode = StatusCodes.Status303SeeOther;
            contexto.Response.Headers.Location = $"{contexto.Request.PathBase}/Login?espera={segundos}";
            return;
        }

        var mensaje = $"Demasiadas solicitudes. Espera {segundos} segundos e inténtalo de nuevo.";
        if (contexto.Request.Path.StartsWithSegments("/api"))
            await contexto.Response.WriteAsJsonAsync(new { title = mensaje, code = "DEMASIADAS_SOLICITUDES" }, ct);
        else
        {
            contexto.Response.ContentType = "text/plain; charset=utf-8";
            await contexto.Response.WriteAsync(mensaje, ct);
        }
    }
}

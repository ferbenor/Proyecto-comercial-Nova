using System.Net;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.FileProviders;

namespace Nova.Infrastructure;

// El sitio publicado pasa por el proxy de Cloudflare. Sin este ajuste la aplicacion ve la IP de Cloudflare
// y todos los visitantes compartirian el mismo limite de solicitudes.
public static class ProxyCloudflare
{
    // Rangos publicados por Cloudflare: https://www.cloudflare.com/ips/
    private static readonly string[] RedesCloudflare =
    [
        "173.245.48.0/20", "103.21.244.0/22", "103.22.200.0/22", "103.31.4.0/22", "141.101.64.0/18",
        "108.162.192.0/18", "190.93.240.0/20", "188.114.96.0/20", "197.234.240.0/22", "198.41.128.0/17",
        "162.158.0.0/15", "104.16.0.0/13", "104.24.0.0/14", "172.64.0.0/13", "131.0.72.0/22",
        "2400:cb00::/32", "2606:4700::/32", "2803:f800::/32", "2405:b500::/32", "2405:8100::/32",
        "2a06:98c0::/29", "2c0f:f248::/32"
    ];

    public static IServiceCollection AgregarProxyCloudflare(this IServiceCollection servicios)
    {
        servicios.Configure<ForwardedHeadersOptions>(opciones =>
        {
            // Cloudflare envia la IP del visitante en CF-Connecting-IP.
            // Solo se acepta si la conexion viene de una red de Cloudflare; otra IP no puede falsificarla.
            opciones.ForwardedHeaders = ForwardedHeaders.XForwardedFor;
            opciones.ForwardedForHeaderName = "CF-Connecting-IP";
            opciones.ForwardLimit = 1;
            opciones.KnownProxies.Clear();
            opciones.KnownIPNetworks.Clear();
            foreach (var red in RedesCloudflare) opciones.KnownIPNetworks.Add(System.Net.IPNetwork.Parse(red));
        });
        return servicios;
    }

    public static IApplicationBuilder UsarProxyCloudflare(this WebApplication app)
    {
        app.UseForwardedHeaders();

        // Renovacion de Let's Encrypt: el cliente ACME deja los archivos del reto en la carpeta del sitio.
        // La aplicacion atiende todas las rutas, asi que los sirve ella misma.
        if (!app.Environment.IsDevelopment())
        {
            var carpeta = Path.Combine(app.Environment.ContentRootPath, ".well-known", "acme-challenge");
            Directory.CreateDirectory(carpeta);
            app.UseStaticFiles(new StaticFileOptions
            {
                FileProvider = new PhysicalFileProvider(carpeta),
                RequestPath = "/.well-known/acme-challenge",
                ServeUnknownFileTypes = true,
                DefaultContentType = "text/plain"
            });
        }
        return app;
    }
}

using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.Extensions.Options;
using Npgsql;
using Nova.Datos;
using Nova.Infrastructure;
using Nova.Servicios;

var builder = WebApplication.CreateBuilder(args);

// La clave de la base va en appsettings.Local.json (no se versiona ni se publica) en desarrollo y en el servidor.
// Las variables de entorno y la linea de comandos se vuelven a agregar para que tengan prioridad sobre ese archivo.
builder.Configuration.AddJsonFile("appsettings.Local.json", optional: true)
    .AddEnvironmentVariables()
    .AddCommandLine(args);

builder.Services.AddControllersWithViews();
builder.Services.AddRazorPages();
builder.Services.AddHttpContextAccessor();
// Base de datos: un NpgsqlDataSource compartido administra el pool de conexiones a PostgreSQL.
builder.Services.AddOptions<OpcionesBaseDatos>().BindConfiguration(OpcionesBaseDatos.Seccion);
builder.Services.AddSingleton(services =>
    NpgsqlDataSource.Create(services.GetRequiredService<IOptions<OpcionesBaseDatos>>().Value.CadenaConexion()));
builder.Services.AddSingleton<ServicioClaves>();
builder.Services.AddSingleton<InicializadorBaseDatos>();
// Limites de solicitudes por minuto: 5 intentos de login y un tope general por usuario o IP.
builder.Services.AgregarLimitesSolicitudes();
// IP real del visitante cuando el sitio esta detras de Cloudflare.
builder.Services.AgregarProxyCloudflare();

// Inyeccion de dependencias: los controladores reciben interfaces, no clases concretas.
builder.Services.AddScoped<IServicioAutenticacion, ServicioAutenticacion>();
builder.Services.AddScoped<IServicioPersonal, ServicioPersonal>();
builder.Services.AddScoped<IServicioCatalogo, ServicioCatalogo>();
builder.Services.AddScoped<IServicioVentas, ServicioVentas>();
builder.Services.AddScoped<IServicioDashboard, ServicioDashboard>();
builder.Services.AddScoped<IAlmacenImagenes, AlmacenImagenesLocal>();
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.LoginPath = "/Login";
        options.Cookie.Name = "Nova.Session";
        options.Cookie.HttpOnly = true;
        options.Cookie.SecurePolicy = builder.Environment.IsDevelopment()
            ? CookieSecurePolicy.SameAsRequest
            : CookieSecurePolicy.Always;
        options.SlidingExpiration = false;
        options.Events.OnValidatePrincipal = NovaSessionPolicy.ValidateAsync;
        options.Events.OnRedirectToLogin = context =>
        {
            if (context.Request.Path.StartsWithSegments("/api")) context.Response.StatusCode = 401;
            else context.Response.Redirect(context.RedirectUri);
            return Task.CompletedTask;
        };
        options.Events.OnRedirectToAccessDenied = context =>
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return Task.CompletedTask;
        };
    });
var app = builder.Build();

// Crea la base, aplica el esquema y carga datos de demostracion antes de atender solicitudes.
await app.Services.GetRequiredService<InicializadorBaseDatos>().EjecutarAsync();

app.UsarProxyCloudflare();
app.UseStaticFiles();
app.UseRouting();
app.UseAuthentication();
app.UsarLimitesSolicitudes();
app.UseAuthorization();
app.MapControllers();
app.MapRazorPages();
app.MapFallbackToPage("{**path}", "/NotFound")
    .WithMetadata(new HttpMethodMetadata(["GET", "HEAD"]));

app.Run();

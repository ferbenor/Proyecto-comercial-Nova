using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Npgsql;
using Nova.Datos;
using Nova.Servicios;

namespace Nova.Pruebas;

// Base de datos real de PostgreSQL exclusiva para pruebas (nova_pruebas).
// Se borra y se vuelve a crear al iniciar, asi cada corrida empieza limpia y no toca la base "nova".
public sealed class BaseDatosPruebas : IAsyncLifetime
{
    public OpcionesBaseDatos Opciones { get; } = LeerOpciones();

    // Usa la misma configuracion que la aplicacion: appsettings.json, appsettings.Local.json
    // (excluido de Git) y variables de entorno (BaseDatos__Clave o PGPASSWORD).
    // La clave nunca se escribe en el codigo.
    private static OpcionesBaseDatos LeerOpciones()
    {
        var raiz = new DirectoryInfo(AppContext.BaseDirectory);
        while (raiz is not null && !File.Exists(Path.Combine(raiz.FullName, "Nova.csproj"))) raiz = raiz.Parent;
        var config = new ConfigurationBuilder()
            .AddJsonFile(Path.Combine(raiz?.FullName ?? ".", "appsettings.json"), optional: true)
            .AddJsonFile(Path.Combine(raiz?.FullName ?? ".", "appsettings.Local.json"), optional: true)
            .AddEnvironmentVariables()
            .Build();

        var opciones = config.GetSection(OpcionesBaseDatos.Seccion).Get<OpcionesBaseDatos>() ?? new OpcionesBaseDatos();
        opciones.Nombre = "nova_pruebas";
        opciones.Servidor = Environment.GetEnvironmentVariable("NOVA_PRUEBAS_SERVIDOR") ?? opciones.Servidor;
        opciones.Usuario = Environment.GetEnvironmentVariable("PGUSER") ?? opciones.Usuario;
        opciones.Clave = Environment.GetEnvironmentVariable("PGPASSWORD") ?? opciones.Clave;
        if (string.IsNullOrEmpty(opciones.Clave))
            throw new InvalidOperationException("Las pruebas necesitan la clave de PostgreSQL: créela en appsettings.Local.json " +
                "(copiando appsettings.Local.ejemplo.json) o defina la variable de entorno PGPASSWORD.");
        return opciones;
    }

    public NpgsqlDataSource Fuente { get; private set; } = null!;
    public ServicioClaves Claves { get; } = new();
    public Guid AdminId { get; private set; }

    public async Task InitializeAsync()
    {
        await using (var conexion = new NpgsqlConnection(Opciones.CadenaConexion("postgres")))
        {
            await conexion.OpenAsync();
            await using var borrar = new NpgsqlCommand("drop database if exists nova_pruebas with (force)", conexion);
            await borrar.ExecuteNonQueryAsync();
        }
        Fuente = NpgsqlDataSource.Create(Opciones.CadenaConexion());
        await new InicializadorBaseDatos(Options.Create(Opciones), Fuente, Claves, NullLogger<InicializadorBaseDatos>.Instance)
            .EjecutarAsync();
        AdminId = (Guid)(await Escalar("select id from usuarios where correo = 'admin@nova.local'"))!;
    }

    public async Task DisposeAsync() => await Fuente.DisposeAsync();

    // Crea un producto propio para la prueba, con el stock indicado.
    public async Task<long> CrearProductoAsync(int stock, decimal precio = 10m)
    {
        await using var cmd = Fuente.CreateCommand("""
            insert into productos (sku, nombre, marca_id, categoria_id, precio, stock)
            values (@sku, @nombre, (select min(id) from marcas), (select min(id) from categorias), @precio, @stock)
            returning id
            """);
        var sku = "PRUEBA-" + Guid.NewGuid().ToString("N")[..10].ToUpperInvariant();
        cmd.Parameters.AddWithValue("sku", sku);
        cmd.Parameters.AddWithValue("nombre", "Producto de prueba " + sku);
        cmd.Parameters.AddWithValue("precio", precio);
        cmd.Parameters.AddWithValue("stock", stock);
        return (long)(await cmd.ExecuteScalarAsync())!;
    }

    // Crea n vendedores activos y devuelve sus identificadores.
    public async Task<List<Guid>> CrearVendedoresAsync(int n)
    {
        var ids = new List<Guid>();
        for (var i = 0; i < n; i++)
        {
            await using var cmd = Fuente.CreateCommand("""
                insert into usuarios (correo, clave_hash, nombres, apellidos, rol)
                values (@correo, @clave, 'Vendedor', @apellido, 'seller') returning id
                """);
            cmd.Parameters.AddWithValue("correo", $"vendedor.{Guid.NewGuid():N}@prueba.local");
            cmd.Parameters.AddWithValue("clave", Claves.Generar("Vende2026"));
            cmd.Parameters.AddWithValue("apellido", $"Prueba {i + 1}");
            ids.Add((Guid)(await cmd.ExecuteScalarAsync())!);
        }
        return ids;
    }

    public async Task<int> StockAsync(long producto) =>
        (int)(await Escalar("select stock from productos where id = @p", ("p", producto)))!;

    public async Task<long> ContarAsync(string sql, params (string, object)[] parametros) =>
        (long)(await Escalar(sql, parametros))!;

    public async Task<object?> Escalar(string sql, params (string Nombre, object Valor)[] parametros)
    {
        await using var cmd = Fuente.CreateCommand(sql);
        foreach (var (nombre, valor) in parametros) cmd.Parameters.AddWithValue(nombre, valor);
        return await cmd.ExecuteScalarAsync();
    }
}

[CollectionDefinition("BaseDatos")]
public sealed class ColeccionBaseDatos : ICollectionFixture<BaseDatosPruebas>;

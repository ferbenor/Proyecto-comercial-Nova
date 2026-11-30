using Microsoft.Extensions.Options;
using Npgsql;
using Nova.Servicios;

namespace Nova.Datos;

// Prepara la base de datos al iniciar: crea la base si no existe, aplica el esquema
// (idempotente) y carga datos de demostracion solo cuando no existen.
public sealed class InicializadorBaseDatos(IOptions<OpcionesBaseDatos> opciones, NpgsqlDataSource fuente,
    ServicioClaves claves, ILogger<InicializadorBaseDatos> logger)
{
    public async Task EjecutarAsync(CancellationToken ct = default)
    {
        var config = opciones.Value;
        await CrearBaseSiNoExisteAsync(config, ct);

        var rutaEsquema = Path.Combine(AppContext.BaseDirectory, "Datos", "esquema.sql");
        var esquema = await File.ReadAllTextAsync(rutaEsquema, ct);
        await using (var cmd = fuente.CreateCommand(esquema))
            await cmd.ExecuteNonQueryAsync(ct);

        if (config.CargarDatosDemo) await CargarDatosDemoAsync(ct);
        logger.LogInformation("Base de datos {Base} lista en {Servidor}.", config.Nombre, config.Servidor);
    }

    private static async Task CrearBaseSiNoExisteAsync(OpcionesBaseDatos config, CancellationToken ct)
    {
        await using var conexion = new NpgsqlConnection(config.CadenaConexion("postgres"));
        try
        {
            await conexion.OpenAsync(ct);
        }
        catch (Exception ex) when (ex is NpgsqlException or TimeoutException)
        {
            // Mensaje claro para quien clona el proyecto y aun no configuro la clave
            throw new InvalidOperationException(MensajeConexion(config, ex), ex);
        }
        await using var existe = new NpgsqlCommand("select 1 from pg_database where datname = @nombre", conexion);
        existe.Parameters.AddWithValue("nombre", config.Nombre);
        if (await existe.ExecuteScalarAsync(ct) is not null) return;
        // El nombre no admite parametros en CREATE DATABASE; se escapa como identificador.
        var nombre = "\"" + config.Nombre.Replace("\"", "\"\"") + "\"";
        await using var crear = new NpgsqlCommand($"create database {nombre} encoding 'UTF8'", conexion);
        await crear.ExecuteNonQueryAsync(ct);
    }

    private static string MensajeConexion(OpcionesBaseDatos config, Exception ex)
    {
        var causa = ex is PostgresException { SqlState: "28P01" }
            ? $"PostgreSQL rechazó la clave del usuario \"{config.Usuario}\"."
            : string.IsNullOrEmpty(config.Clave)
                ? "No hay clave configurada para PostgreSQL."
                : $"No se pudo conectar a PostgreSQL en {config.Servidor}:{config.Puerto} ({ex.Message}).";
        return causa + Environment.NewLine +
            "Copie appsettings.Local.ejemplo.json como appsettings.Local.json y escriba en \"Clave\" la clave " +
            $"del usuario \"{config.Usuario}\" de su PostgreSQL, o defina la variable de entorno BaseDatos__Clave. " +
            "Verifique también que el servicio de PostgreSQL esté iniciado.";
    }

    private async Task CargarDatosDemoAsync(CancellationToken ct)
    {
        await using var conexion = await fuente.OpenConnectionAsync(ct);
        await using var tx = await conexion.BeginTransactionAsync(ct);

        // Usuarios de prueba. Si el correo ya existe no se modifica (no se pisan claves cambiadas).
        var usuarios = new (string Correo, string Clave, string Nombres, string Apellidos, string Rol)[]
        {
            ("admin@nova.local", "Admin2026", "Fernando", "Ordonez", "admin"),
            ("ana.torres@nova.local", "Vende2026", "Ana", "Torres", "seller"),
            ("luis.mendoza@nova.local", "Vende2026", "Luis", "Mendoza", "seller"),
            ("carla.vera@nova.local", "Vende2026", "Carla", "Vera", "seller")
        };
        foreach (var u in usuarios)
        {
            await using var cmd = new NpgsqlCommand("""
                insert into usuarios (correo, clave_hash, nombres, apellidos, rol)
                values (@correo, @clave, @nombres, @apellidos, @rol)
                on conflict (correo) do nothing
                """, conexion, tx);
            cmd.Parameters.AddWithValue("correo", u.Correo);
            cmd.Parameters.AddWithValue("clave", claves.Generar(u.Clave));
            cmd.Parameters.AddWithValue("nombres", u.Nombres);
            cmd.Parameters.AddWithValue("apellidos", u.Apellidos);
            cmd.Parameters.AddWithValue("rol", u.Rol);
            await cmd.ExecuteNonQueryAsync(ct);
        }

        // Catalogos, productos y clientes. ON CONFLICT DO NOTHING: nunca reinicia el stock existente.
        const string catalogo = """
            insert into marcas (nombre) values ('HP'), ('Lenovo'), ('Samsung'), ('Logitech'), ('Epson'), ('Kingston')
            on conflict (nombre) do nothing;
            insert into categorias (nombre) values ('Laptops'), ('Monitores'), ('Accesorios'), ('Impresoras'),
                ('Almacenamiento'), ('Celulares')
            on conflict (nombre) do nothing;

            insert into productos (sku, nombre, descripcion, marca_id, categoria_id, precio, stock, stock_minimo)
            select d.sku, d.nombre, d.descripcion, m.id, c.id, d.precio, d.stock, d.minimo
            from (values
                ('NOVA-LAP-001', 'Laptop HP 15 Core i5 16GB', 'Laptop para oficina con SSD de 512 GB', 'HP', 'Laptops', 689.00, 12, 3),
                ('NOVA-LAP-002', 'Laptop Lenovo IdeaPad 3 Ryzen 5', 'Pantalla de 15.6 pulgadas', 'Lenovo', 'Laptops', 599.90, 4, 3),
                ('NOVA-LAP-003', 'Laptop Lenovo ThinkPad E14', 'Equipo empresarial', 'Lenovo', 'Laptops', 945.00, 1, 2),
                ('NOVA-MON-001', 'Monitor Samsung 24 pulgadas FHD', 'Panel IPS 75 Hz', 'Samsung', 'Monitores', 139.99, 15, 4),
                ('NOVA-MON-002', 'Monitor HP 27 pulgadas QHD', 'Panel IPS con HDMI y DisplayPort', 'HP', 'Monitores', 289.00, 6, 2),
                ('NOVA-ACC-001', 'Mouse inalambrico Logitech M185', 'Receptor USB', 'Logitech', 'Accesorios', 14.50, 40, 10),
                ('NOVA-ACC-002', 'Teclado Logitech K120', 'Teclado USB en espanol', 'Logitech', 'Accesorios', 12.90, 25, 8),
                ('NOVA-ACC-003', 'Audifonos Logitech H390', 'Audifonos USB con microfono', 'Logitech', 'Accesorios', 39.00, 3, 5),
                ('NOVA-ACC-004', 'Webcam Logitech C920', 'Camara Full HD', 'Logitech', 'Accesorios', 79.00, 0, 2),
                ('NOVA-IMP-001', 'Impresora Epson EcoTank L3250', 'Multifuncion con WiFi', 'Epson', 'Impresoras', 219.00, 7, 2),
                ('NOVA-IMP-002', 'Impresora HP Smart Tank 580', 'Multifuncion con tanque de tinta', 'HP', 'Impresoras', 199.00, 2, 2),
                ('NOVA-ALM-001', 'SSD Kingston NV2 1TB', 'Unidad NVMe PCIe 4.0', 'Kingston', 'Almacenamiento', 64.99, 18, 5),
                ('NOVA-ALM-002', 'Memoria USB Kingston 64GB', 'USB 3.2', 'Kingston', 'Almacenamiento', 8.75, 50, 10),
                ('NOVA-ALM-003', 'Memoria RAM Kingston 16GB DDR4', 'Modulo SODIMM 3200 MHz', 'Kingston', 'Almacenamiento', 42.00, 9, 3),
                ('NOVA-CEL-001', 'Samsung Galaxy A15 128GB', 'Celular liberado', 'Samsung', 'Celulares', 189.00, 10, 3),
                ('NOVA-CEL-002', 'Samsung Galaxy A35 256GB', 'Celular liberado', 'Samsung', 'Celulares', 349.00, 5, 2)
            ) as d(sku, nombre, descripcion, marca, categoria, precio, stock, minimo)
            join marcas m on m.nombre = d.marca
            join categorias c on c.nombre = d.categoria
            on conflict (sku) do nothing;

            insert into clientes (identificacion, nombre, correo, telefono) values
                ('0912345678', 'Maria Fernanda Lopez', 'mflopez@correo.com', '0991234567'),
                ('0923456789', 'Jorge Andrade', 'jandrade@correo.com', '0987654321'),
                ('0990012345001', 'Tecnoservicios del Pacifico S.A.', 'compras@tecnopacifico.com', '042345678'),
                ('1712345678', 'Paola Cevallos', 'pcevallos@correo.com', '0974561230'),
                ('0934567890', 'Ricardo Salazar', 'rsalazar@correo.com', '0962223344')
            on conflict (identificacion) do nothing;
            """;
        await using (var cmd = new NpgsqlCommand(catalogo, conexion, tx))
            await cmd.ExecuteNonQueryAsync(ct);

        await tx.CommitAsync(ct);
    }
}

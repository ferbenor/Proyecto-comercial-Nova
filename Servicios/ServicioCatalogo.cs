using Npgsql;
using Nova.Dtos;
using Nova.Models;

namespace Nova.Servicios;

// Productos, marcas, categorias e historial de existencias.
public sealed class ServicioCatalogo(NpgsqlDataSource fuente) : IServicioCatalogo
{
    public async Task<List<Producto>> ProductosAsync(long? marca, long? categoria, string? buscar, long? id, CancellationToken ct)
    {
        await using var cmd = fuente.CreateCommand();
        var condiciones = new List<string>();
        if (marca.HasValue) { condiciones.Add("p.marca_id = @marca"); cmd.Parameters.AddWithValue("marca", marca.Value); }
        if (categoria.HasValue) { condiciones.Add("p.categoria_id = @categoria"); cmd.Parameters.AddWithValue("categoria", categoria.Value); }
        if (id.HasValue) { condiciones.Add("p.id = @id"); cmd.Parameters.AddWithValue("id", id.Value); }
        if (!string.IsNullOrWhiteSpace(buscar))
        {
            condiciones.Add("(p.nombre ilike @patron or p.sku ilike @patron)");
            cmd.Parameters.AddWithValue("patron", ConsultasProducto.Patron(buscar));
        }
        cmd.CommandText = ConsultasProducto.Seleccion
            + (condiciones.Count > 0 ? " where " + string.Join(" and ", condiciones) : "") + " order by p.id";
        return await ConsultasProducto.ListarAsync(cmd, ct);
    }

    public Task<List<CatalogoOpcion>> MarcasAsync(bool soloActivas, CancellationToken ct) => OpcionesAsync("marcas", soloActivas, ct);
    public Task<List<CatalogoOpcion>> CategoriasAsync(bool soloActivas, CancellationToken ct) => OpcionesAsync("categorias", soloActivas, ct);

    private async Task<List<CatalogoOpcion>> OpcionesAsync(string tabla, bool soloActivas, CancellationToken ct)
    {
        // La tabla viene de un valor fijo del codigo, nunca del usuario.
        await using var cmd = fuente.CreateCommand($"select id, nombre from {tabla}{(soloActivas ? " where activo" : "")} order by nombre");
        var lista = new List<CatalogoOpcion>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) lista.Add(new(r.GetInt64(0), r.GetString(1)));
        return lista;
    }

    public async Task<ProductoHistorialDto?> ProductoHistorialAsync(long id, CancellationToken ct)
    {
        await using var cmd = fuente.CreateCommand("select id, nombre, sku, creado_en from productos where id = @id");
        cmd.Parameters.AddWithValue("id", id);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        return await r.ReadAsync(ct) ? new(r.GetInt64(0), r.GetString(1), r.GetString(2), r.GetFieldValue<DateTimeOffset>(3)) : null;
    }

    public async Task<List<MovimientoStockDto>> MovimientosAsync(long id, long? antesDe, CancellationToken ct)
    {
        await using var cmd = fuente.CreateCommand($"""
            select m.id, m.tipo, m.creado_en, m.cantidad, m.stock_anterior, m.stock_nuevo, m.motivo, m.venta_id,
                   trim(concat_ws(' ', u.nombres, u.apellidos)), v.estado,
                   trim(concat_ws(' ', uv.nombres, uv.apellidos)), cl.nombre
            from movimientos_stock m
            join usuarios u on u.id = m.usuario_id
            left join ventas v on v.id = m.venta_id
            left join usuarios uv on uv.id = v.vendedor_id
            left join clientes cl on cl.id = v.cliente_id
            where m.producto_id = @id {(antesDe.HasValue ? "and m.id < @antes" : "")}
            order by m.id desc limit 21
            """);
        cmd.Parameters.AddWithValue("id", id);
        if (antesDe.HasValue) cmd.Parameters.AddWithValue("antes", antesDe.Value);
        var lista = new List<MovimientoStockDto>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
            lista.Add(new(r.GetInt64(0), r.GetString(1), r.GetFieldValue<DateTimeOffset>(2), r.GetInt32(3), r.GetInt32(4),
                r.GetInt32(5), r.IsDBNull(6) ? null : r.GetString(6), r.IsDBNull(7) ? null : r.GetInt64(7), r.GetString(8),
                r.IsDBNull(9) ? null : r.GetString(9), r.IsDBNull(10) ? null : r.GetString(10), r.IsDBNull(11) ? null : r.GetString(11)));
        return lista;
    }

    public async Task<long> CrearAsync(CrearProductoInput input, CancellationToken ct)
    {
        // El stock inicial siempre es cero: las entradas se registran con AgregarStockAsync.
        await using var cmd = fuente.CreateCommand("""
            insert into productos (sku, nombre, descripcion, marca_id, categoria_id, precio, stock_minimo, imagen, activo)
            values (@sku, @nombre, @descripcion, @marca, @categoria, @precio, @minimo, @imagen, @activo)
            returning id
            """);
        cmd.Parameters.AddWithValue("sku", input.Sku.Trim().ToUpperInvariant());
        AgregarDatosProducto(cmd, input);
        try { return (long)(await cmd.ExecuteScalarAsync(ct))!; }
        catch (PostgresException ex) { throw Traducir(ex, "El código SKU ya está registrado. Usa otro código."); }
    }

    public async Task<int> EditarAsync(long id, CrearProductoInput input, CancellationToken ct)
    {
        if (input.Version is not { } version)
            throw new OperacionException(400, "VERSION_REQUERIDA", "Vuelve a abrir el producto antes de editarlo.");

        // Concurrencia optimista: solo se actualiza si nadie cambio el producto desde que se abrio el formulario.
        // El SKU y el stock no se editan aqui.
        await using var cmd = fuente.CreateCommand("""
            update productos set nombre = @nombre, descripcion = @descripcion, marca_id = @marca,
                   categoria_id = @categoria, precio = @precio, stock_minimo = @minimo, imagen = @imagen,
                   activo = @activo, version = version + 1, actualizado_en = now()
            where id = @id and version = @version
            returning version
            """);
        cmd.Parameters.AddWithValue("id", id);
        cmd.Parameters.AddWithValue("version", version);
        AgregarDatosProducto(cmd, input);
        object? nueva;
        try { nueva = await cmd.ExecuteScalarAsync(ct); }
        catch (PostgresException ex) { throw Traducir(ex, "Los datos entran en conflicto con otro producto."); }
        if (nueva is int v) return v;

        await using var existe = fuente.CreateCommand("select version from productos where id = @id");
        existe.Parameters.AddWithValue("id", id);
        return await existe.ExecuteScalarAsync(ct) is null
            ? throw new OperacionException(404, "PRODUCTO_NO_EXISTE", "El producto no existe.")
            : throw new OperacionException(409, "CONFLICTO_VERSION",
                "Otro usuario modificó este producto mientras lo editabas. Cierra el formulario, revisa los datos actuales y vuelve a intentarlo.");
    }

    public async Task<int> AgregarStockAsync(long id, StockEntradaInput input, Guid usuario, CancellationToken ct)
    {
        var motivo = string.IsNullOrWhiteSpace(input.Observaciones) ? input.Motivo : $"{input.Motivo}: {input.Observaciones.Trim()}";
        if (!string.IsNullOrWhiteSpace(input.PuntoIngreso)) motivo += $"\nPunto de ingreso: {input.PuntoIngreso.Trim()}";

        await using var conexion = await fuente.OpenConnectionAsync(ct);
        await using var tx = await conexion.BeginTransactionAsync(ct);
        // El incremento y el movimiento se guardan juntos: si falla uno, no se guarda ninguno.
        await using var sumar = new NpgsqlCommand("""
            update productos set stock = stock + @cantidad, actualizado_en = now()
            where id = @id and activo returning stock
            """, conexion, tx);
        sumar.Parameters.AddWithValue("id", id);
        sumar.Parameters.AddWithValue("cantidad", input.Cantidad);
        object? stock;
        try { stock = await sumar.ExecuteScalarAsync(ct); }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.NumericValueOutOfRange)
        {
            throw new OperacionException(409, "STOCK_MAXIMO", "La cantidad supera el stock máximo admitido para este producto.");
        }
        if (stock is not int nuevo)
            throw new OperacionException(409, "PRODUCTO_NO_DISPONIBLE", "El producto ya no está disponible para registrar el ingreso.");

        await using var movimiento = new NpgsqlCommand("""
            insert into movimientos_stock (producto_id, tipo, cantidad, stock_anterior, stock_nuevo, motivo, usuario_id)
            values (@id, 'entrada', @cantidad, @anterior, @nuevo, @motivo, @usuario)
            """, conexion, tx);
        movimiento.Parameters.AddWithValue("id", id);
        movimiento.Parameters.AddWithValue("cantidad", input.Cantidad);
        movimiento.Parameters.AddWithValue("anterior", nuevo - input.Cantidad);
        movimiento.Parameters.AddWithValue("nuevo", nuevo);
        movimiento.Parameters.AddWithValue("motivo", motivo);
        movimiento.Parameters.AddWithValue("usuario", usuario);
        await movimiento.ExecuteNonQueryAsync(ct);
        await tx.CommitAsync(ct);
        return nuevo;
    }

    private static void AgregarDatosProducto(NpgsqlCommand cmd, CrearProductoInput input)
    {
        cmd.Parameters.AddWithValue("nombre", input.Nombre.Trim());
        cmd.Parameters.AddWithValue("descripcion", string.IsNullOrWhiteSpace(input.Descripcion) ? DBNull.Value : input.Descripcion.Trim());
        cmd.Parameters.AddWithValue("marca", input.MarcaId);
        cmd.Parameters.AddWithValue("categoria", input.CategoriaId);
        cmd.Parameters.AddWithValue("precio", input.Precio);
        cmd.Parameters.AddWithValue("minimo", input.StockMinimo);
        cmd.Parameters.AddWithValue("imagen", string.IsNullOrWhiteSpace(input.Imagen) ? DBNull.Value : input.Imagen.Trim());
        cmd.Parameters.AddWithValue("activo", input.Activo);
    }

    private static OperacionException Traducir(PostgresException ex, string mensajeDuplicado) => ex.SqlState switch
    {
        PostgresErrorCodes.UniqueViolation => new(409, "DUPLICADO", mensajeDuplicado),
        PostgresErrorCodes.ForeignKeyViolation or PostgresErrorCodes.CheckViolation =>
            new(400, "DATOS_INVALIDOS", "Revisa los datos del producto y selecciona una marca y categoría válidas."),
        _ => new(500, "ERROR_BASE_DATOS", "No se pudo guardar el producto.")
    };
}

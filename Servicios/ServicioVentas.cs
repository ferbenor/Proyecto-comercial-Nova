using Npgsql;
using Nova.Dtos;
using Nova.Models;

namespace Nova.Servicios;

// Reglas de la venta: busqueda para el punto de venta, prevalidacion y registro transaccional.
public sealed class ServicioVentas(NpgsqlDataSource fuente) : IServicioVentas
{
    public const int TamanoPagina = 8;

    public async Task<List<Producto>> ProductosAsync(string? buscar, long? categoria, int pagina, CancellationToken ct)
    {
        await using var cmd = fuente.CreateCommand();
        var sql = ConsultasProducto.Seleccion + " where p.activo";
        if (categoria.HasValue) { sql += " and p.categoria_id = @categoria"; cmd.Parameters.AddWithValue("categoria", categoria.Value); }
        if (!string.IsNullOrWhiteSpace(buscar))
        {
            sql += " and (p.nombre ilike @patron or p.sku ilike @patron)";
            cmd.Parameters.AddWithValue("patron", ConsultasProducto.Patron(buscar));
        }
        // Se pide un registro extra para saber si existe una pagina siguiente.
        cmd.CommandText = sql + " order by p.nombre, p.id limit @limite offset @desde";
        cmd.Parameters.AddWithValue("limite", TamanoPagina + 1);
        cmd.Parameters.AddWithValue("desde", (pagina - 1L) * TamanoPagina);
        return await ConsultasProducto.ListarAsync(cmd, ct);
    }

    public async Task<List<CatalogoOpcion>> ClientesAsync(string? buscar, CancellationToken ct)
    {
        await using var cmd = fuente.CreateCommand();
        cmd.CommandText = "select id, nombre from clientes"
            + (string.IsNullOrWhiteSpace(buscar) ? "" : " where nombre ilike @patron or identificacion ilike @patron")
            + " order by nombre, id limit 20";
        if (!string.IsNullOrWhiteSpace(buscar)) cmd.Parameters.AddWithValue("patron", ConsultasProducto.Patron(buscar));
        var lista = new List<CatalogoOpcion>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) lista.Add(new(r.GetInt64(0), r.GetString(1)));
        return lista;
    }

    // Prevalidacion informativa para la pantalla. No reserva stock: la decision final
    // se toma dentro de la transaccion de RegistrarAsync.
    public async Task<VentaValidacionDto> ValidarAsync(ValidarVentaInput input, CancellationToken ct)
    {
        await using var cmd = fuente.CreateCommand(ConsultasProducto.Seleccion + " where p.id = any(@ids)");
        cmd.Parameters.AddWithValue("ids", input.Items.Select(x => x.ProductoId).ToArray());
        var productos = (await ConsultasProducto.ListarAsync(cmd, ct)).ToDictionary(p => p.Id);

        var lineas = new List<VentaLineaDto>();
        var errores = new List<string>();
        if (input.ClienteId.HasValue && !await ClienteExisteAsync(input.ClienteId.Value, ct))
            errores.Add("El cliente seleccionado no está disponible.");
        foreach (var item in input.Items)
        {
            if (!productos.TryGetValue(item.ProductoId, out var p) || !p.Activo)
            {
                errores.Add($"El producto {item.ProductoId} ya no está disponible.");
                continue;
            }
            if (!p.PuedeVender(item.Cantidad))
                errores.Add(p.Stock == 0
                    ? $"{p.Nombre} no tiene existencias. No se puede vender."
                    : $"Stock insuficiente para {p.Nombre}: solicitaste {item.Cantidad} y hay {p.Stock} unidades disponibles.");
            lineas.Add(new(p.Id, p.Nombre, p.Sku, item.Cantidad, p.Stock, p.Precio, p.Precio * item.Cantidad, p.Imagen));
        }
        return new(errores.Count == 0, lineas.Sum(x => x.Subtotal), lineas, errores);
    }

    // Registra cabecera, detalle y movimientos en una sola transaccion.
    // Cada descuento usa UPDATE ... WHERE stock >= cantidad: PostgreSQL bloquea la fila mientras
    // la actualiza, asi que si veinte vendedores compiten por la ultima unidad solo uno la obtiene.
    public async Task<VentaRegistrada> RegistrarAsync(RegistrarVentaInput input, Guid vendedor, CancellationToken ct)
    {
        await using var conexion = await fuente.OpenConnectionAsync(ct);

        var previa = await BuscarPorSolicitudAsync(conexion, input.RequestId, vendedor, ct);
        if (previa is not null) return previa;

        await using var tx = await conexion.BeginTransactionAsync(ct);
        var venta = new Venta(input.RequestId, vendedor, input.ClienteId);
        var stockFinal = new Dictionary<long, int>();

        // Se recorren los productos en orden de id para que dos ventas con los mismos productos
        // bloqueen las filas en el mismo orden y no se produzca un interbloqueo.
        foreach (var item in input.Items.OrderBy(x => x.ProductoId))
        {
            await using var descontar = new NpgsqlCommand("""
                update productos set stock = stock - @cantidad, actualizado_en = now()
                where id = @id and activo and stock >= @cantidad
                returning nombre, precio, stock
                """, conexion, tx);
            descontar.Parameters.AddWithValue("id", item.ProductoId);
            descontar.Parameters.AddWithValue("cantidad", item.Cantidad);
            await using (var r = await descontar.ExecuteReaderAsync(ct))
            {
                if (await r.ReadAsync(ct))
                {
                    venta.AgregarLinea(new LineaVenta(item.ProductoId, r.GetString(0), item.Cantidad, r.GetDecimal(1)));
                    stockFinal[item.ProductoId] = r.GetInt32(2);
                    continue;
                }
            }
            // No se pudo descontar: se averigua el motivo, se revierte todo y se informa.
            var motivo = await MotivoRechazoAsync(conexion, tx, item, ct);
            await tx.RollbackAsync(ct);
            throw motivo;
        }

        long ventaId;
        await using (var cabecera = new NpgsqlCommand("""
            insert into ventas (solicitud_id, vendedor_id, cliente_id, total)
            values (@solicitud, @vendedor, @cliente, @total) returning id
            """, conexion, tx))
        {
            cabecera.Parameters.AddWithValue("solicitud", venta.SolicitudId);
            cabecera.Parameters.AddWithValue("vendedor", venta.VendedorId);
            cabecera.Parameters.AddWithValue("cliente", venta.ClienteId.HasValue ? venta.ClienteId.Value : DBNull.Value);
            cabecera.Parameters.AddWithValue("total", venta.Total);
            try { ventaId = (long)(await cabecera.ExecuteScalarAsync(ct))!; }
            catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UniqueViolation)
            {
                // Otro envio con el mismo UUID se guardo primero: se devuelve esa venta.
                await tx.RollbackAsync(ct);
                return await BuscarPorSolicitudAsync(conexion, input.RequestId, vendedor, ct)
                    ?? throw new OperacionException(409, "REQUEST_ID_REUSED", "Este identificador ya pertenece a otro pedido.");
            }
            catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.ForeignKeyViolation)
            {
                await tx.RollbackAsync(ct);
                throw new OperacionException(400, "INVALID_REFERENCE", "El cliente seleccionado ya no está disponible.");
            }
        }

        foreach (var linea in venta.Lineas)
        {
            await using var detalle = new NpgsqlCommand("""
                insert into detalles_ventas (venta_id, producto_id, cantidad, precio_unitario, subtotal)
                values (@venta, @producto, @cantidad, @precio, @subtotal);
                insert into movimientos_stock (producto_id, tipo, cantidad, stock_anterior, stock_nuevo, motivo, venta_id, usuario_id)
                values (@producto, 'venta', @cantidad, @nuevo + @cantidad, @nuevo, 'Venta #' || @venta, @venta, @vendedor);
                """, conexion, tx);
            detalle.Parameters.AddWithValue("venta", ventaId);
            detalle.Parameters.AddWithValue("producto", linea.ProductoId);
            detalle.Parameters.AddWithValue("cantidad", linea.Cantidad);
            detalle.Parameters.AddWithValue("precio", linea.PrecioUnitario);
            detalle.Parameters.AddWithValue("subtotal", linea.Subtotal);
            detalle.Parameters.AddWithValue("nuevo", stockFinal[linea.ProductoId]);
            detalle.Parameters.AddWithValue("vendedor", vendedor);
            await detalle.ExecuteNonQueryAsync(ct);
        }

        await tx.CommitAsync(ct);
        return new VentaRegistrada(ventaId, venta.Total, false);
    }

    private static async Task<VentaRegistrada?> BuscarPorSolicitudAsync(NpgsqlConnection conexion, Guid solicitud, Guid vendedor, CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand("select id, total, vendedor_id from ventas where solicitud_id = @solicitud", conexion);
        cmd.Parameters.AddWithValue("solicitud", solicitud);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct)) return null;
        if (r.GetGuid(2) != vendedor)
            throw new OperacionException(409, "REQUEST_ID_REUSED", "Este identificador ya pertenece a otro pedido.");
        return new VentaRegistrada(r.GetInt64(0), r.GetDecimal(1), true);
    }

    private static async Task<OperacionException> MotivoRechazoAsync(NpgsqlConnection conexion, NpgsqlTransaction tx,
        VentaItemInput item, CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand("select nombre, stock, activo from productos where id = @id", conexion, tx);
        cmd.Parameters.AddWithValue("id", item.ProductoId);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct) || !r.GetBoolean(2))
            return new OperacionException(400, "INVALID_REFERENCE", $"El producto {item.ProductoId} ya no está disponible.");
        var (nombre, stock) = (r.GetString(0), r.GetInt32(1));
        return new OperacionException(409, "INSUFFICIENT_STOCK", stock == 0
            ? $"{nombre} se agotó. No se registró la venta y no se descontó ningún producto."
            : $"Stock insuficiente para {nombre}: solicitaste {item.Cantidad} y hay {stock} disponibles. No se registró la venta.");
    }

    private async Task<bool> ClienteExisteAsync(long id, CancellationToken ct)
    {
        await using var cmd = fuente.CreateCommand("select 1 from clientes where id = @id");
        cmd.Parameters.AddWithValue("id", id);
        return await cmd.ExecuteScalarAsync(ct) is not null;
    }

    // Devuelve el comprobante de una venta. El vendedor solo puede ver sus propias ventas;
    // el administrador puede ver cualquiera. Si no corresponde se responde como inexistente.
    public async Task<ComprobanteVentaDto?> ComprobanteAsync(long ventaId, Guid usuario, bool esAdmin, CancellationToken ct)
    {
        await using var conexion = await fuente.OpenConnectionAsync(ct);
        ComprobanteVentaDto? comprobante;
        await using (var cabecera = new NpgsqlCommand("""
            select v.id, v.creado_en, v.total, v.estado,
                   coalesce(nullif(trim(concat_ws(' ', u.nombres, u.apellidos)), ''), u.correo),
                   coalesce(c.nombre, 'Consumidor final'), c.identificacion
            from ventas v
            join usuarios u on u.id = v.vendedor_id
            left join clientes c on c.id = v.cliente_id
            where v.id = @id and (@admin or v.vendedor_id = @usuario)
            """, conexion))
        {
            cabecera.Parameters.AddWithValue("id", ventaId);
            cabecera.Parameters.AddWithValue("admin", esAdmin);
            cabecera.Parameters.AddWithValue("usuario", usuario);
            await using var r = await cabecera.ExecuteReaderAsync(ct);
            if (!await r.ReadAsync(ct)) return null;
            comprobante = new(r.GetInt64(0), r.GetDateTime(1), r.GetString(4), r.GetString(5),
                r.IsDBNull(6) ? null : r.GetString(6), r.GetString(3), r.GetDecimal(2), []);
        }
        await using var detalle = new NpgsqlCommand("""
            select coalesce(p.nombre, 'Producto no disponible'), p.sku, d.cantidad, d.precio_unitario, d.subtotal
            from detalles_ventas d
            left join productos p on p.id = d.producto_id
            where d.venta_id = @id
            order by d.id
            """, conexion);
        detalle.Parameters.AddWithValue("id", ventaId);
        await using var filas = await detalle.ExecuteReaderAsync(ct);
        while (await filas.ReadAsync(ct))
            comprobante.Lineas.Add(new(filas.GetString(0), filas.IsDBNull(1) ? null : filas.GetString(1),
                filas.GetInt32(2), filas.GetDecimal(3), filas.GetDecimal(4)));
        return comprobante;
    }
}

using System.ComponentModel.DataAnnotations;
using Nova.Dtos;
using Nova.Servicios;
using Xunit.Abstractions;

namespace Nova.Pruebas;

// Casos de prueba del registro de ventas contra PostgreSQL real.
[Collection("BaseDatos")]
public sealed class VentasPruebas(BaseDatosPruebas bd, ITestOutputHelper salida)
{
    private ServicioVentas Servicio => new(bd.Fuente);

    private static RegistrarVentaInput Pedido(params (long Producto, int Cantidad)[] lineas) => new()
    {
        RequestId = Guid.NewGuid(),
        Items = lineas.Select(x => new VentaItemInput { ProductoId = x.Producto, Cantidad = x.Cantidad }).ToList()
    };

    [Fact(DisplayName = "CP-01 Venta valida con dos productos guarda cabecera, detalle y descuenta stock")]
    public async Task VentaValidaConDosProductos()
    {
        var a = await bd.CrearProductoAsync(stock: 10, precio: 25.50m);
        var b = await bd.CrearProductoAsync(stock: 5, precio: 100m);
        var vendedor = (await bd.CrearVendedoresAsync(1))[0];

        var r = await Servicio.RegistrarAsync(Pedido((a, 2), (b, 1)), vendedor, default);

        Assert.Equal(151m, r.Total);
        Assert.Equal(8, await bd.StockAsync(a));
        Assert.Equal(4, await bd.StockAsync(b));
        Assert.Equal(2, await bd.ContarAsync("select count(*) from detalles_ventas where venta_id = @v", ("v", r.VentaId)));
        Assert.Equal(2, await bd.ContarAsync("select count(*) from movimientos_stock where venta_id = @v", ("v", r.VentaId)));
        salida.WriteLine($"Venta #{r.VentaId} total {r.Total}; stock A 10->8, stock B 5->4; 2 detalles y 2 movimientos.");
    }

    [Fact(DisplayName = "CP-02 Si una linea no tiene stock se rechaza toda la venta y no cambia nada")]
    public async Task UnaLineaSinStockRevierteTodo()
    {
        var a = await bd.CrearProductoAsync(stock: 10);
        var b = await bd.CrearProductoAsync(stock: 2);
        var vendedor = (await bd.CrearVendedoresAsync(1))[0];
        var ventasAntes = await bd.ContarAsync("select count(*) from ventas");

        var error = await Assert.ThrowsAsync<OperacionException>(() => Servicio.RegistrarAsync(Pedido((a, 3), (b, 5)), vendedor, default));

        Assert.Equal(409, error.Estado);
        Assert.Equal("INSUFFICIENT_STOCK", error.Codigo);
        Assert.Equal(10, await bd.StockAsync(a)); // la primera linea se habia descontado y se revirtio
        Assert.Equal(2, await bd.StockAsync(b));
        Assert.Equal(ventasAntes, await bd.ContarAsync("select count(*) from ventas"));
        salida.WriteLine($"Rechazada con 409: {error.Message} Stock A sigue en 10 y B en 2.");
    }

    [Fact(DisplayName = "CP-03 Cantidad cero se rechaza en la validacion de entrada")]
    public void CantidadCeroInvalida()
    {
        var item = new VentaItemInput { ProductoId = 1, Cantidad = 0 };
        var errores = new List<ValidationResult>();
        var valido = Validator.TryValidateObject(item, new ValidationContext(item), errores, validateAllProperties: true);

        Assert.False(valido);
        Assert.Contains(errores, e => e.ErrorMessage == "La cantidad debe ser mayor a cero.");
        // El modelo de dominio tambien protege la regla aunque alguien omita la validacion.
        var venta = new Models.Venta(Guid.NewGuid(), Guid.NewGuid(), null);
        Assert.Throws<ArgumentException>(() => venta.AgregarLinea(new Models.LineaVenta(1, "X", 0, 10m)));
    }

    [Fact(DisplayName = "CP-04 Producto inexistente se rechaza sin cambios")]
    public async Task ProductoInexistente()
    {
        var vendedor = (await bd.CrearVendedoresAsync(1))[0];
        var ventasAntes = await bd.ContarAsync("select count(*) from ventas");

        var error = await Assert.ThrowsAsync<OperacionException>(() => Servicio.RegistrarAsync(Pedido((999_999, 1)), vendedor, default));

        Assert.Equal(400, error.Estado);
        Assert.Equal(ventasAntes, await bd.ContarAsync("select count(*) from ventas"));
    }

    [Fact(DisplayName = "CP-05 Veinte vendedores compiten por la ultima unidad: solo uno vende")]
    public async Task VeinteVendedoresUltimaUnidad()
    {
        var producto = await bd.CrearProductoAsync(stock: 1);
        var vendedores = await bd.CrearVendedoresAsync(20);
        var inicio = new TaskCompletionSource();

        // Las 20 solicitudes esperan la misma senal para salir al mismo tiempo.
        var intentos = vendedores.Select(v => Task.Run(async () =>
        {
            await inicio.Task;
            try { await Servicio.RegistrarAsync(Pedido((producto, 1)), v, default); return "aprobada"; }
            catch (OperacionException ex) { return ex.Codigo; }
        })).ToList();
        inicio.SetResult();
        var resultados = await Task.WhenAll(intentos);

        Assert.Equal(1, resultados.Count(x => x == "aprobada"));
        Assert.Equal(19, resultados.Count(x => x == "INSUFFICIENT_STOCK"));
        Assert.Equal(0, await bd.StockAsync(producto));
        Assert.Equal(1, await bd.ContarAsync("select count(*) from detalles_ventas where producto_id = @p", ("p", producto)));
        salida.WriteLine($"20 intentos simultaneos: {resultados.Count(x => x == "aprobada")} aprobado, "
            + $"{resultados.Count(x => x == "INSUFFICIENT_STOCK")} rechazados por stock. Stock final 0.");
    }

    [Fact(DisplayName = "CP-06 Quedan 5 unidades y dos vendedores piden 4 y 3 al mismo tiempo")]
    public async Task DosVentasQueSumanMasQueElStock()
    {
        var producto = await bd.CrearProductoAsync(stock: 5);
        var vendedores = await bd.CrearVendedoresAsync(2);
        var inicio = new TaskCompletionSource();
        var pedidos = new[] { 4, 3 };

        var intentos = pedidos.Select((cantidad, i) => Task.Run(async () =>
        {
            await inicio.Task;
            try { await Servicio.RegistrarAsync(Pedido((producto, cantidad)), vendedores[i], default); return cantidad; }
            catch (OperacionException) { return 0; }
        })).ToList();
        inicio.SetResult();
        var vendidas = (await Task.WhenAll(intentos)).Sum();

        Assert.True(vendidas is 4 or 3, "Solo una de las dos ventas puede confirmarse.");
        Assert.Equal(5 - vendidas, await bd.StockAsync(producto));
        salida.WriteLine($"Se confirmo la venta de {vendidas} unidades; stock final {5 - vendidas}. Nunca negativo.");
    }

    [Fact(DisplayName = "CP-07 Reenviar la misma venta (mismo UUID) no la duplica")]
    public async Task ReintentoNoDuplica()
    {
        var producto = await bd.CrearProductoAsync(stock: 10);
        var vendedor = (await bd.CrearVendedoresAsync(1))[0];
        var pedido = Pedido((producto, 2));

        var primera = await Servicio.RegistrarAsync(pedido, vendedor, default);
        var segunda = await Servicio.RegistrarAsync(pedido, vendedor, default);

        Assert.False(primera.Repetida);
        Assert.True(segunda.Repetida);
        Assert.Equal(primera.VentaId, segunda.VentaId);
        Assert.Equal(8, await bd.StockAsync(producto));
    }

    [Fact(DisplayName = "CP-14 El comprobante muestra el detalle y solo lo ve el vendedor o el administrador")]
    public async Task ComprobanteDeVenta()
    {
        var producto = await bd.CrearProductoAsync(stock: 10, precio: 25m);
        var vendedores = await bd.CrearVendedoresAsync(2);
        var venta = await Servicio.RegistrarAsync(Pedido((producto, 3)), vendedores[0], default);

        var propio = await Servicio.ComprobanteAsync(venta.VentaId, vendedores[0], false, default);
        var ajeno = await Servicio.ComprobanteAsync(venta.VentaId, vendedores[1], false, default);
        var admin = await Servicio.ComprobanteAsync(venta.VentaId, bd.AdminId, true, default);

        Assert.NotNull(propio);
        Assert.Equal(75m, propio.Total);
        Assert.Equal("Consumidor final", propio.Cliente);
        var linea = Assert.Single(propio.Lineas);
        Assert.Equal(3, linea.Cantidad);
        Assert.Equal(75m, linea.Subtotal);
        Assert.Null(ajeno);
        Assert.NotNull(admin);
    }

    [Fact(DisplayName = "CP-08 La prevalidacion informa stock insuficiente sin modificar datos")]
    public async Task PrevalidacionNoEscribe()
    {
        var producto = await bd.CrearProductoAsync(stock: 3);
        var r = await Servicio.ValidarAsync(new ValidarVentaInput { Items = [new() { ProductoId = producto, Cantidad = 4 }] }, default);

        Assert.False(r.Valida);
        Assert.Single(r.Errores);
        Assert.Equal(3, await bd.StockAsync(producto));
    }
}

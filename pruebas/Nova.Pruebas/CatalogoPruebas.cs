using Nova.Dtos;
using Nova.Models;
using Nova.Servicios;
using Xunit.Abstractions;

namespace Nova.Pruebas;

// Edicion concurrente de productos, entradas de stock y autenticacion.
[Collection("BaseDatos")]
public sealed class CatalogoPruebas(BaseDatosPruebas bd, ITestOutputHelper salida)
{
    private ServicioCatalogo Servicio => new(bd.Fuente);

    private async Task<CrearProductoInput> FormularioAsync(long id)
    {
        var p = (await Servicio.ProductosAsync(null, null, null, id, default)).Single();
        return new CrearProductoInput
        {
            Nombre = p.Nombre, Sku = p.Sku, CategoriaId = p.CategoriaId, MarcaId = p.MarcaId, Precio = p.Precio,
            StockMinimo = p.StockMinimo, Activo = p.Activo, Descripcion = p.Descripcion, Imagen = p.Imagen, Version = p.Version
        };
    }

    [Fact(DisplayName = "CP-09 Dos empleados editan el mismo producto: el segundo recibe conflicto")]
    public async Task EdicionConcurrenteDetectaConflicto()
    {
        var id = await bd.CrearProductoAsync(stock: 5, precio: 50m);
        // Ambos empleados abren el formulario y leen la misma version.
        var empleadoA = await FormularioAsync(id);
        var empleadoB = await FormularioAsync(id);

        empleadoA.Precio = 55m;
        var nuevaVersion = await Servicio.EditarAsync(id, empleadoA, default);
        empleadoB.Precio = 40m;
        var error = await Assert.ThrowsAsync<OperacionException>(() => Servicio.EditarAsync(id, empleadoB, default));

        Assert.Equal(409, error.Estado);
        Assert.Equal("CONFLICTO_VERSION", error.Codigo);
        var actual = (await Servicio.ProductosAsync(null, null, null, id, default)).Single();
        Assert.Equal(55m, actual.Precio); // se conserva el cambio de A; B no lo sobrescribe
        Assert.Equal(nuevaVersion, actual.Version);
        salida.WriteLine($"A guardo precio 55 (version {nuevaVersion}). B intento guardar 40 con version vieja: 409 CONFLICTO_VERSION.");
    }

    [Fact(DisplayName = "CP-10 Entrada de stock suma existencias y registra el movimiento")]
    public async Task EntradaDeStock()
    {
        var id = await bd.CrearProductoAsync(stock: 2);
        var stock = await Servicio.AgregarStockAsync(id, new StockEntradaInput { Cantidad = 8, Motivo = "Ingreso de mercadería" }, bd.AdminId, default);

        Assert.Equal(10, stock);
        var movimientos = await Servicio.MovimientosAsync(id, null, default);
        Assert.Single(movimientos);
        Assert.Equal(("entrada", 2, 10), (movimientos[0].Tipo, movimientos[0].StockAnterior, movimientos[0].StockNuevo));
    }

    [Fact(DisplayName = "CP-11 La base de datos impide stock negativo aunque se salte la aplicacion")]
    public async Task RestriccionStockNoNegativo()
    {
        var id = await bd.CrearProductoAsync(stock: 1);
        await Assert.ThrowsAsync<Npgsql.PostgresException>(() =>
            bd.Escalar("update productos set stock = stock - 5 where id = @p", ("p", id)));
        Assert.Equal(1, await bd.StockAsync(id));
    }

    [Fact(DisplayName = "CP-12 Estado del producto segun stock y stock minimo")]
    public void EstadoDelProducto()
    {
        Producto Con(int stock, bool activo = true) => new(1, "X", "SKU", 10m, stock, 3, activo, null, null, null);
        Assert.Equal("disponible", Con(10).Estado);
        Assert.Equal("bajo", Con(3).Estado);
        Assert.Equal("agotado", Con(0).Estado);
        Assert.Equal("inactivo", Con(10, activo: false).Estado);
        Assert.True(Con(3).PuedeVender(3));
        Assert.False(Con(3).PuedeVender(4));
        Assert.False(Con(10, activo: false).PuedeVender(1));
    }

    [Fact(DisplayName = "CP-13 Login: la clave se guarda como hash y solo acepta la clave correcta")]
    public async Task Autenticacion()
    {
        var auth = new ServicioAutenticacion(bd.Fuente, bd.Claves);
        var hash = (string)(await bd.Escalar("select clave_hash from usuarios where correo = 'admin@nova.local'"))!;

        Assert.NotEqual("Admin2026", hash);
        Assert.NotNull(await auth.ValidarCredencialesAsync("ADMIN@nova.local ", "Admin2026", default));
        Assert.Null(await auth.ValidarCredencialesAsync("admin@nova.local", "otra-clave", default));
        Assert.Null(await auth.ValidarCredencialesAsync("nadie@nova.local", "Admin2026", default));
    }
}

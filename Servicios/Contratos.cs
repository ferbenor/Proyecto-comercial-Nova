using Nova.Dtos;
using Nova.Models;

namespace Nova.Servicios;

// Interfaces de los servicios. Los controladores dependen de estos contratos y no de
// PostgreSQL: se puede cambiar el almacenamiento sin tocar los controladores ni las vistas.

public interface IServicioAutenticacion
{
    Task<UsuarioSesion?> ValidarCredencialesAsync(string correo, string clave, CancellationToken ct);
}

public interface IServicioPersonal
{
    Task<PerfilAccesoDto?> PerfilActivoAsync(Guid id, CancellationToken ct);
    Task<bool> EsAdministradorAsync(Guid id, CancellationToken ct);
    Task<IReadOnlyList<VendedorDto>> ListarAsync(CancellationToken ct);
    Task<VendedorDto?> DetalleAsync(Guid id, CancellationToken ct);
    Task<List<ComprobanteVendedorDto>> ComprobantesAsync(Guid id, long? antesDe, CancellationToken ct);
    Task CrearCuentaAsync(CrearCuentaVendedorInput input, Guid actor, CancellationToken ct);
    Task EditarCuentaAsync(Guid id, CuentaVendedorInput input, CancellationToken ct);
    Task CambiarClaveAsync(Guid id, string clave, CancellationToken ct);
    Task EditarPerfilAsync(Guid id, EditarVendedorInput input, CancellationToken ct);
}

public interface IServicioCatalogo
{
    Task<List<Producto>> ProductosAsync(long? marca, long? categoria, string? buscar, long? id, CancellationToken ct);
    Task<List<CatalogoOpcion>> MarcasAsync(bool soloActivas, CancellationToken ct);
    Task<List<CatalogoOpcion>> CategoriasAsync(bool soloActivas, CancellationToken ct);
    Task<ProductoHistorialDto?> ProductoHistorialAsync(long id, CancellationToken ct);
    Task<List<MovimientoStockDto>> MovimientosAsync(long id, long? antesDe, CancellationToken ct);
    Task<long> CrearAsync(CrearProductoInput input, CancellationToken ct);
    Task<int> EditarAsync(long id, CrearProductoInput input, CancellationToken ct);
    Task<int> AgregarStockAsync(long id, StockEntradaInput input, Guid usuario, CancellationToken ct);
}

public interface IServicioVentas
{
    Task<List<Producto>> ProductosAsync(string? buscar, long? categoria, int pagina, CancellationToken ct);
    Task<List<CatalogoOpcion>> ClientesAsync(string? buscar, CancellationToken ct);
    Task<VentaValidacionDto> ValidarAsync(ValidarVentaInput input, CancellationToken ct);
    Task<VentaRegistrada> RegistrarAsync(RegistrarVentaInput input, Guid vendedor, CancellationToken ct);
    Task<ComprobanteVentaDto?> ComprobanteAsync(long ventaId, Guid usuario, bool esAdmin, CancellationToken ct);
}

public interface IServicioDashboard
{
    Task<DashboardDto> ObtenerAsync(string periodo, int pagina, CancellationToken ct);
    Task<DashboardVentaDetalle?> DetalleAsync(long id, CancellationToken ct);
}

public interface IAlmacenImagenes
{
    Task<ImagenProductoSubida> GuardarAsync(IFormFile archivo, CancellationToken ct);
}

public sealed record UsuarioSesion(Guid Id, string Correo, string Rol, string Nombres, string Apellidos, bool Activo);
public sealed record VentaRegistrada(long VentaId, decimal Total, bool Repetida);
public sealed record ImagenProductoSubida(string Ruta, string Url);

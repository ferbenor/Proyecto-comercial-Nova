namespace Nova.Models;

// Renglon del detalle de una venta.
public sealed record LineaVenta(long ProductoId, string Nombre, int Cantidad, decimal PrecioUnitario)
{
    public decimal Subtotal => Cantidad * PrecioUnitario;
}

// Cabecera de la venta. Encapsula sus lineas: solo se agregan por medio de AgregarLinea,
// que valida la cantidad y evita productos repetidos.
public sealed class Venta
{
    private readonly List<LineaVenta> lineas = [];

    public Venta(Guid solicitudId, Guid vendedorId, long? clienteId)
    {
        if (solicitudId == Guid.Empty) throw new ArgumentException("La venta necesita un identificador de solicitud.");
        SolicitudId = solicitudId;
        VendedorId = vendedorId;
        ClienteId = clienteId;
    }

    public Guid SolicitudId { get; }
    public Guid VendedorId { get; }
    public long? ClienteId { get; }
    public IReadOnlyList<LineaVenta> Lineas => lineas;
    public decimal Total => lineas.Sum(x => x.Subtotal);

    public void AgregarLinea(LineaVenta linea)
    {
        if (linea.Cantidad <= 0) throw new ArgumentException("La cantidad debe ser mayor a cero.");
        if (linea.PrecioUnitario <= 0) throw new ArgumentException("El precio debe ser mayor a cero.");
        if (lineas.Any(x => x.ProductoId == linea.ProductoId))
            throw new ArgumentException("Cada producto debe aparecer una sola vez.");
        lineas.Add(linea);
    }
}

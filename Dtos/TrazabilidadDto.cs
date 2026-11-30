namespace Nova.Dtos;

public sealed record ProductoHistorialDto(long Id, string Nombre, string Sku, DateTimeOffset CreadoEn);

public sealed record MovimientoStockDto(long Id, string Tipo, DateTimeOffset Fecha, int Cantidad,
    int StockAnterior, int StockNuevo, string? Motivo, long? VentaId, string? Responsable,
    string? EstadoVenta, string? Vendedor, string? Comprador);

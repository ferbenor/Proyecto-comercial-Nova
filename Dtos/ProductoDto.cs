namespace Nova.Dtos;

// Datos del producto que viajan al navegador (o a una futura app movil) en formato JSON.
public sealed record ProductoDto(long Id, string Nombre, string Sku, decimal Precio, int Stock,
    int StockMinimo, bool Activo, string Estado, string? Imagen, Models.CatalogoOpcion? Marca,
    Models.CatalogoOpcion? Categoria, string? Descripcion, long MarcaId, long CategoriaId, int Version)
{
    public static ProductoDto DesdeModelo(Models.Producto p) =>
        new(p.Id, p.Nombre, p.Sku, p.Precio, p.Stock, p.StockMinimo, p.Activo, p.Estado, p.Imagen,
            p.Marca, p.Categoria, p.Descripcion, p.MarcaId, p.CategoriaId, p.Version);
}

public sealed record ProductosKpiDto(int Total, int Disponibles, int StockBajo, int Agotados);

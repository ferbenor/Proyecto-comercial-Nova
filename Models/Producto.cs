namespace Nova.Models;

// Opcion simple de un catalogo (marca, categoria o cliente).
public sealed record CatalogoOpcion(long Id, string Nombre);

// Modelo de dominio del producto. Las reglas de estado de inventario viven aqui
// y no en la vista ni en el controlador.
public sealed record Producto(long Id, string Nombre, string Sku, decimal Precio, int Stock,
    int StockMinimo, bool Activo, string? Imagen, CatalogoOpcion? Marca, CatalogoOpcion? Categoria,
    string? Descripcion = null, long MarcaId = 0, long CategoriaId = 0, int Version = 1)
{
    public string Estado => !Activo ? "inactivo" : Stock == 0 ? "agotado"
        : Stock <= StockMinimo ? "bajo" : "disponible";

    // Regla de negocio: solo se puede vender un producto activo con existencias suficientes.
    public bool PuedeVender(int cantidad) => Activo && cantidad > 0 && Stock >= cantidad;
}

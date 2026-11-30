using Npgsql;
using Nova.Models;

namespace Nova.Servicios;

// Consulta base de productos y conversion de una fila a objeto Producto.
// Se comparte entre el catalogo y las ventas para no repetir SQL.
internal static class ConsultasProducto
{
    public const string Seleccion = """
        select p.id, p.nombre, p.sku, p.precio, p.stock, p.stock_minimo, p.activo, p.imagen,
               m.id, m.nombre, c.id, c.nombre, p.descripcion, p.version
        from productos p
        join marcas m on m.id = p.marca_id
        join categorias c on c.id = p.categoria_id
        """;

    public static Producto Leer(NpgsqlDataReader r) => new(
        r.GetInt64(0), r.GetString(1), r.GetString(2), r.GetDecimal(3), r.GetInt32(4), r.GetInt32(5),
        r.GetBoolean(6), r.IsDBNull(7) ? null : r.GetString(7),
        new CatalogoOpcion(r.GetInt64(8), r.GetString(9)), new CatalogoOpcion(r.GetInt64(10), r.GetString(11)),
        r.IsDBNull(12) ? null : r.GetString(12), r.GetInt64(8), r.GetInt64(10), r.GetInt32(13));

    // Patron para ILIKE: escapa los comodines que escribe el usuario.
    public static string Patron(string texto) =>
        "%" + texto.Trim().Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%";

    public static async Task<List<Producto>> ListarAsync(NpgsqlCommand cmd, CancellationToken ct)
    {
        var lista = new List<Producto>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) lista.Add(Leer(r));
        return lista;
    }
}

using System.Text.Json;
using Npgsql;
using Nova.Dtos;

namespace Nova.Servicios;

// Indicadores del panel administrativo. El calculo se hace en PostgreSQL (funciones
// dashboard_resumen y dashboard_venta) y aqui solo se convierte el JSON a objetos.
public sealed class ServicioDashboard(NpgsqlDataSource fuente) : IServicioDashboard
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<DashboardDto> ObtenerAsync(string periodo, int pagina, CancellationToken ct)
    {
        await using var cmd = fuente.CreateCommand("select dashboard_resumen(@periodo, @pagina)::text");
        cmd.Parameters.AddWithValue("periodo", periodo);
        cmd.Parameters.AddWithValue("pagina", pagina);
        var json = (string)(await cmd.ExecuteScalarAsync(ct))!;
        return JsonSerializer.Deserialize<DashboardDto>(json, Json)
            ?? throw new JsonException("El panel no devolvio datos.");
    }

    public async Task<DashboardVentaDetalle?> DetalleAsync(long id, CancellationToken ct)
    {
        await using var cmd = fuente.CreateCommand("select dashboard_venta(@id)::text");
        cmd.Parameters.AddWithValue("id", id);
        return await cmd.ExecuteScalarAsync(ct) is string json
            ? JsonSerializer.Deserialize<DashboardVentaDetalle>(json, Json) : null;
    }
}

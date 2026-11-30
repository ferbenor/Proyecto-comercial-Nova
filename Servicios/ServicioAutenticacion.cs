using Npgsql;

namespace Nova.Servicios;

// Valida correo y clave contra la tabla usuarios.
public sealed class ServicioAutenticacion(NpgsqlDataSource fuente, ServicioClaves claves) : IServicioAutenticacion
{
    public async Task<UsuarioSesion?> ValidarCredencialesAsync(string correo, string clave, CancellationToken ct)
    {
        await using var cmd = fuente.CreateCommand("""
            select id, correo, clave_hash, rol, nombres, apellidos, activo
            from usuarios where correo = @correo
            """);
        cmd.Parameters.AddWithValue("correo", correo.Trim().ToLowerInvariant());
        await using var r = await cmd.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct)) return null;
        if (!claves.Verificar(r.GetString(2), clave)) return null;
        return new UsuarioSesion(r.GetGuid(0), r.GetString(1), r.GetString(3), r.GetString(4), r.GetString(5), r.GetBoolean(6));
    }
}

using Npgsql;
using Nova.Dtos;

namespace Nova.Servicios;

// Administracion de usuarios: perfiles, cuentas, claves y comprobantes por vendedor.
public sealed class ServicioPersonal(NpgsqlDataSource fuente, ServicioClaves claves) : IServicioPersonal
{
    private const string Directorio = """
        select u.id, u.nombres, u.apellidos, u.correo, u.rol, u.activo,
               count(v.id), coalesce(sum(v.total), 0)
        from usuarios u
        left join ventas v on v.vendedor_id = u.id and v.estado = 'completada'
        """;

    public async Task<PerfilAccesoDto?> PerfilActivoAsync(Guid id, CancellationToken ct)
    {
        await using var cmd = fuente.CreateCommand("select rol, nombres, apellidos from usuarios where id = @id and activo");
        cmd.Parameters.AddWithValue("id", id);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        return await r.ReadAsync(ct) ? new(r.GetString(0), r.GetString(1), r.GetString(2)) : null;
    }

    public async Task<bool> EsAdministradorAsync(Guid id, CancellationToken ct) =>
        (await PerfilActivoAsync(id, ct))?.Role == "admin";

    public async Task<IReadOnlyList<VendedorDto>> ListarAsync(CancellationToken ct)
    {
        await using var cmd = fuente.CreateCommand(Directorio + " group by u.id order by u.apellidos, u.nombres, u.id");
        return await LeerDirectorioAsync(cmd, ct);
    }

    public async Task<VendedorDto?> DetalleAsync(Guid id, CancellationToken ct)
    {
        await using var cmd = fuente.CreateCommand(Directorio + " where u.id = @id group by u.id");
        cmd.Parameters.AddWithValue("id", id);
        return (await LeerDirectorioAsync(cmd, ct)).SingleOrDefault();
    }

    private static async Task<List<VendedorDto>> LeerDirectorioAsync(NpgsqlCommand cmd, CancellationToken ct)
    {
        var lista = new List<VendedorDto>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
            lista.Add(new(r.GetGuid(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetString(4),
                r.GetBoolean(5), r.GetInt64(6), r.GetDecimal(7)));
        return lista;
    }

    public async Task<List<ComprobanteVendedorDto>> ComprobantesAsync(Guid id, long? antesDe, CancellationToken ct)
    {
        await using var cmd = fuente.CreateCommand($"""
            select id, creado_en, total from ventas
            where vendedor_id = @id and estado = 'completada' {(antesDe.HasValue ? "and id < @antes" : "")}
            order by id desc limit 21
            """);
        cmd.Parameters.AddWithValue("id", id);
        if (antesDe.HasValue) cmd.Parameters.AddWithValue("antes", antesDe.Value);
        var lista = new List<ComprobanteVendedorDto>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) lista.Add(new(r.GetInt64(0), r.GetFieldValue<DateTimeOffset>(1), r.GetDecimal(2)));
        return lista;
    }

    public async Task CrearCuentaAsync(CrearCuentaVendedorInput input, Guid actor, CancellationToken ct)
    {
        // OperacionId lo genera el formulario: si el envio se repite, no se crea una segunda cuenta.
        await using var cmd = fuente.CreateCommand("""
            insert into usuarios (id, correo, clave_hash, nombres, apellidos, rol, activo, creado_por)
            values (@id, @correo, @clave, @nombres, @apellidos, @rol, @activo, @actor)
            on conflict (id) do nothing
            """);
        cmd.Parameters.AddWithValue("id", input.OperacionId);
        cmd.Parameters.AddWithValue("correo", input.Email.Trim().ToLowerInvariant());
        cmd.Parameters.AddWithValue("clave", claves.Generar(input.Clave));
        cmd.Parameters.AddWithValue("nombres", input.Nombre.Trim());
        cmd.Parameters.AddWithValue("apellidos", input.Apellido.Trim());
        cmd.Parameters.AddWithValue("rol", input.Rol);
        cmd.Parameters.AddWithValue("activo", input.Activo ?? true);
        cmd.Parameters.AddWithValue("actor", actor);
        try { await cmd.ExecuteNonQueryAsync(ct); }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UniqueViolation)
        {
            throw new OperacionException(409, "CORREO_EN_USO", "El correo ya está en uso por otra cuenta.");
        }
    }

    public async Task EditarCuentaAsync(Guid id, CuentaVendedorInput input, CancellationToken ct)
    {
        await using var cmd = fuente.CreateCommand("""
            update usuarios set correo = @correo, nombres = @nombres, apellidos = @apellidos, rol = @rol, activo = @activo
            where id = @id
            """);
        cmd.Parameters.AddWithValue("id", id);
        cmd.Parameters.AddWithValue("correo", input.Email.Trim().ToLowerInvariant());
        cmd.Parameters.AddWithValue("nombres", input.Nombre.Trim());
        cmd.Parameters.AddWithValue("apellidos", input.Apellido.Trim());
        cmd.Parameters.AddWithValue("rol", input.Rol);
        cmd.Parameters.AddWithValue("activo", input.Activo ?? true);
        int filas;
        try { filas = await cmd.ExecuteNonQueryAsync(ct); }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UniqueViolation)
        {
            throw new OperacionException(409, "CORREO_EN_USO", "El correo ya está en uso por otra cuenta.");
        }
        if (filas == 0) throw new OperacionException(404, "USUARIO_NO_EXISTE", "La cuenta ya no está disponible.");
    }

    public async Task CambiarClaveAsync(Guid id, string clave, CancellationToken ct)
    {
        await using var cmd = fuente.CreateCommand("update usuarios set clave_hash = @clave where id = @id");
        cmd.Parameters.AddWithValue("id", id);
        cmd.Parameters.AddWithValue("clave", claves.Generar(clave));
        if (await cmd.ExecuteNonQueryAsync(ct) == 0)
            throw new OperacionException(404, "USUARIO_NO_EXISTE", "La cuenta ya no está disponible.");
    }

    public async Task EditarPerfilAsync(Guid id, EditarVendedorInput input, CancellationToken ct)
    {
        await using var cmd = fuente.CreateCommand("""
            update usuarios set nombres = @nombres, apellidos = @apellidos, activo = @activo
            where id = @id and rol = 'seller'
            """);
        cmd.Parameters.AddWithValue("id", id);
        cmd.Parameters.AddWithValue("nombres", input.Nombre.Trim());
        cmd.Parameters.AddWithValue("apellidos", input.Apellido.Trim());
        cmd.Parameters.AddWithValue("activo", input.Activo ?? true);
        if (await cmd.ExecuteNonQueryAsync(ct) == 0)
            throw new OperacionException(404, "USUARIO_NO_EXISTE", "El perfil de vendedor ya no está disponible.");
    }
}

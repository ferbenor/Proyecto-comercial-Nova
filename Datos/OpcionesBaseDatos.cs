using Npgsql;

namespace Nova.Datos;

// Datos de conexion a PostgreSQL. La clave se coloca en appsettings.Local.json
// (excluido de Git) o en la variable de entorno BaseDatos__Clave.
public sealed class OpcionesBaseDatos
{
    public const string Seccion = "BaseDatos";

    public string Servidor { get; set; } = "localhost";
    public int Puerto { get; set; } = 5432;
    public string Nombre { get; set; } = "nova";
    public string Usuario { get; set; } = "postgres";
    public string Clave { get; set; } = "";
    public bool CargarDatosDemo { get; set; } = true;

    public string CadenaConexion(string? baseDatos = null) => new NpgsqlConnectionStringBuilder
    {
        Host = Servidor,
        Port = Puerto,
        Database = baseDatos ?? Nombre,
        Username = Usuario,
        Password = string.IsNullOrEmpty(Clave) ? null : Clave,
        // Un pool de conexiones permite atender varios vendedores a la vez.
        MaxPoolSize = 50
    }.ConnectionString;
}

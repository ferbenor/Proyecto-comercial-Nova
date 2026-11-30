namespace Nova.Servicios;

// Error de negocio que el controlador traduce a una respuesta HTTP.
// Estado: codigo HTTP sugerido; Codigo: identificador estable para el cliente (web o movil).
public sealed class OperacionException(int estado, string codigo, string mensaje) : Exception(mensaje)
{
    public int Estado { get; } = estado;
    public string Codigo { get; } = codigo;
}

using System.ComponentModel.DataAnnotations;

namespace Nova.Dtos;

public sealed record PerfilAccesoDto(string Role, string? Nombre = null, string? Apellido = null);
public sealed record ComprobanteVendedorDto(long Id, DateTimeOffset Fecha, decimal Total);

public sealed record VendedorDto(Guid Id, string Nombre, string Apellido, string? Email, string Role,
    bool Activo, long Ventas, decimal Total);

public sealed class EditarVendedorInput
{
    [Required, StringLength(80)]
    public string Nombre { get; set; } = "";
    [Required, StringLength(80)]
    public string Apellido { get; set; } = "";
    [Required]
    public bool? Activo { get; set; }
}

using System.ComponentModel.DataAnnotations;

namespace Nova.Dtos;

public sealed class VentaItemInput
{
    [Range(1, long.MaxValue, ErrorMessage = "Selecciona un producto válido.")] public long ProductoId { get; set; }
    [Range(1, int.MaxValue, ErrorMessage = "La cantidad debe ser mayor a cero.")] public int Cantidad { get; set; }
}

public class ValidarVentaInput : IValidatableObject
{
    [Range(1, long.MaxValue)] public long? ClienteId { get; set; }
    [Required, MinLength(1, ErrorMessage = "Agrega al menos un producto."), MaxLength(100)] public List<VentaItemInput> Items { get; set; } = [];

    public IEnumerable<ValidationResult> Validate(ValidationContext context)
    {
        if (Items.Any(x => x is null))
        {
            yield return new ValidationResult("Los artículos no pueden ser nulos.", [nameof(Items)]);
            yield break;
        }
        if (Items.Select(x => x.ProductoId).Distinct().Count() != Items.Count)
            yield return new ValidationResult("Cada producto debe aparecer una sola vez.", [nameof(Items)]);
    }
}

public sealed class RegistrarVentaInput : ValidarVentaInput
{
    // UUID de la operacion generado por el cliente; reintentar con el mismo UUID no duplica la venta.
    public Guid RequestId { get; set; }
}

public sealed record VentaLineaDto(long ProductoId, string Nombre, string Sku, int Cantidad,
    int Stock, decimal Precio, decimal Subtotal, string? Imagen);
public sealed record VentaValidacionDto(bool Valida, decimal Total, List<VentaLineaDto> Items, List<string> Errores);

// Comprobante que se muestra e imprime al confirmar una venta.
public sealed record ComprobanteLineaDto(string Nombre, string? Sku, int Cantidad, decimal PrecioUnitario, decimal Subtotal);
public sealed record ComprobanteVentaDto(long Numero, DateTime Fecha, string Vendedor, string Cliente, string? Identificacion,
    string Estado, decimal Total, List<ComprobanteLineaDto> Lineas);

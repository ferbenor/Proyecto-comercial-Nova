using System.Buffers.Binary;

namespace Nova.Servicios;

// Guarda las imagenes de productos en wwwroot/uploads/productos del propio servidor.
// Implementa IAlmacenImagenes: para usar un almacenamiento en la nube basta otra implementacion.
public sealed class AlmacenImagenesLocal(IWebHostEnvironment entorno) : IAlmacenImagenes
{
    public const int MaxBytes = 5 * 1024 * 1024;
    private const string Carpeta = "uploads/productos";

    public async Task<ImagenProductoSubida> GuardarAsync(IFormFile archivo, CancellationToken ct)
    {
        if (archivo is null || archivo.Length is <= 0 or > MaxBytes)
            throw new OperacionException(400, "IMAGEN_INVALIDA", "Selecciona una imagen de hasta 5 MB.");
        var tipo = archivo.ContentType.ToLowerInvariant();
        if (tipo is not ("image/jpeg" or "image/png" or "image/webp"))
            throw new OperacionException(400, "IMAGEN_INVALIDA", "Solo se admiten imágenes JPEG, PNG y WebP.");

        await using var origen = archivo.OpenReadStream();
        using var memoria = new MemoryStream();
        await origen.CopyToAsync(memoria, ct);
        var bytes = memoria.ToArray();
        // No se confia en el nombre ni en el tipo declarado: se revisa la firma del archivo.
        var extension = DetectarFormato(bytes);
        if (extension is null || extension switch { "jpg" => tipo != "image/jpeg", "png" => tipo != "image/png", _ => tipo != "image/webp" })
            throw new OperacionException(400, "IMAGEN_INVALIDA", "El contenido no corresponde a una imagen JPEG, PNG o WebP válida.");

        var nombre = $"{Guid.NewGuid():N}.{extension}";
        var directorio = Path.Combine(entorno.WebRootPath, "uploads", "productos");
        Directory.CreateDirectory(directorio);
        await File.WriteAllBytesAsync(Path.Combine(directorio, nombre), bytes, ct);
        var ruta = $"/{Carpeta}/{nombre}";
        return new ImagenProductoSubida(ruta, ruta);
    }

    private static string? DetectarFormato(ReadOnlySpan<byte> b)
    {
        if (b.Length >= 32 && b[0] == 0xff && b[1] == 0xd8 && b[2] == 0xff && b[^2] == 0xff && b[^1] == 0xd9) return "jpg";
        if (b.Length >= 45 && b[..8].SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 })
            && b.Slice(12, 4).SequenceEqual("IHDR"u8)
            && BinaryPrimitives.ReadUInt32BigEndian(b.Slice(16, 4)) is > 0 and <= 8192
            && BinaryPrimitives.ReadUInt32BigEndian(b.Slice(20, 4)) is > 0 and <= 8192
            && b.Slice(b.Length - 8, 4).SequenceEqual("IEND"u8)) return "png";
        if (b.Length >= 20 && b[..4].SequenceEqual("RIFF"u8) && b.Slice(8, 4).SequenceEqual("WEBP"u8)
            && BinaryPrimitives.ReadUInt32LittleEndian(b.Slice(4, 4)) == b.Length - 8) return "webp";
        return null;
    }
}

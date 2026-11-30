using Microsoft.AspNetCore.Identity;

namespace Nova.Servicios;

// Genera y verifica hashes de claves con PBKDF2 (PasswordHasher de ASP.NET Core).
// La clave nunca se guarda en texto plano.
public sealed class ServicioClaves
{
    private static readonly object Dueno = new();
    private readonly PasswordHasher<object> hasher = new();

    public string Generar(string clave) => hasher.HashPassword(Dueno, clave);

    public bool Verificar(string hash, string clave) =>
        hasher.VerifyHashedPassword(Dueno, hash, clave) != PasswordVerificationResult.Failed;
}

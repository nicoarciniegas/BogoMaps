using System.Net.Mail;
using System.Text.RegularExpressions;

namespace BogoMaps.Services;

/// <summary>Reglas de validación del formulario de acceso y registro (sin dependencias de MAUI, para poder probarlas).</summary>
public static class CredentialRules
{
    public sealed record PasswordChecks(bool Length, bool Upper, bool Lower, bool Digit, bool Symbol)
    {
        public bool All => Length && Upper && Lower && Digit && Symbol;
    }

    /// <summary>Devuelve un mensaje de error o null si el correo es válido. Exige dominio completo (ej. ana@correo.com).</summary>
    public static string? EmailError(string? email)
    {
        var value = email?.Trim() ?? "";
        if (value.Length == 0) return "Escribe tu correo electrónico.";
        if (!MailAddress.TryCreate(value, out var address) || address.Address != value || !DomainPattern.IsMatch(address.Host))
            return "Introduce un correo válido, por ejemplo ana@correo.com.";
        return null;
    }

    public static PasswordChecks Check(string? password)
    {
        var value = password ?? "";
        return new(value.Length >= 8, value.Any(char.IsUpper), value.Any(char.IsLower), value.Any(char.IsDigit),
            value.Any(c => !char.IsLetterOrDigit(c) && !char.IsWhiteSpace(c)));
    }

    /// <summary>Al iniciar sesión solo se exige que la contraseña no esté vacía; al registrarse, que cumpla todos los requisitos.</summary>
    public static string? PasswordError(string? password, bool register)
    {
        if (string.IsNullOrEmpty(password)) return "Escribe tu contraseña.";
        if (register && !Check(password).All)
            return "La contraseña debe tener al menos 8 caracteres, una mayúscula, una minúscula, un número y un símbolo.";
        return null;
    }

    public static string? ConfirmError(string? password, string? confirmation) =>
        string.IsNullOrEmpty(confirmation) ? "Repite la contraseña." : password != confirmation ? "Las contraseñas no coinciden." : null;

    // Al menos una etiqueta + punto + extensión de 2 o más letras (correo.com, unal.edu.co).
    private static readonly Regex DomainPattern = new(@"^[A-Za-z0-9-]+(\.[A-Za-z0-9-]+)*\.[A-Za-z]{2,}$", RegexOptions.CultureInvariant);
}

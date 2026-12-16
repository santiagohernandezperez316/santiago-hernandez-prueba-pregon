using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Pregon.Api.Dominio;

public static class Finalidad
{
    public const string Contacto = "CONTACTO";
    public const string Correo = "CORREO";
}

public static class EstadoAutorizacion
{
    public const string Otorgada = "OTORGADA";
    public const string NoOtorgada = "NO_OTORGADA";
    public const string Revocada = "REVOCADA";

    public static string DesdeCasilla(bool marcada) => marcada ? Otorgada : NoOtorgada;
}

public static class Canal
{
    public const string FormularioWeb = "FORMULARIO_WEB";
    public const string CentroContacto = "CENTRO_CONTACTO";
    public const string LineaPrivacidad = "LINEA_PRIVACIDAD";
}

public static class Edad
{
    public const int MayoriaDeEdad = 18;
    public const int Maxima = 120;

    public static int Calcular(DateOnly nacimiento, DateOnly hoy)
    {
        var edad = hoy.Year - nacimiento.Year;
        if (hoy.Month < nacimiento.Month || (hoy.Month == nacimiento.Month && hoy.Day < nacimiento.Day))
            edad--;
        return edad;
    }

    public static bool EsMayor(DateOnly nacimiento, DateOnly hoy) => Calcular(nacimiento, hoy) >= MayoriaDeEdad;

    public static bool SuperaElMaximo(DateOnly nacimiento, DateOnly hoy) => Calcular(nacimiento, hoy) > Maxima;
}

public static partial class Normalizacion
{
    private static readonly char[] EspaciosRecortables = [' ', '\t'];

    public static string Texto(string texto) => texto.Normalize(NormalizationForm.FormC).Trim(EspaciosRecortables);

    public static string Correo(string correo) => Texto(correo).ToLowerInvariant();

    public static bool TieneInvisibles(string texto) =>
        texto.EnumerateRunes().Any(r => Rune.GetUnicodeCategory(r) is UnicodeCategory.Control or UnicodeCategory.Format);

    [GeneratedRegex("^3[0-9]{9}$")]
    public static partial Regex CelularValido();

    [GeneratedRegex(@"^[^\s@]+@[^\s@]+\.[^\s@]+$")]
    public static partial Regex CorreoValido();
}

public static class Enmascarado
{
    private const char Punto = '•';

    public static string Correo(string correo)
    {
        var arroba = correo.LastIndexOf('@');
        if (arroba <= 0) return new string(Punto, 5);
        return correo[0] + new string(Punto, 5) + correo[arroba..];
    }

    public static string Celular(string celular) =>
        new string(Punto, 6) + (celular.Length >= 4 ? celular[^4..] : "");
}

using System.Globalization;
using Pregon.Api.Dominio;

namespace Pregon.Api.Features.Prospectos.Registrar;

public static class CodigoError
{
    public const string Requerido = "REQUERIDO";
    public const string Formato = "FORMATO";
    public const string Longitud = "LONGITUD";
    public const string MenorDeEdad = "MENOR_DE_EDAD";
    public const string FechaFutura = "FECHA_FUTURA";
    public const string VersionNoVigente = "VERSION_NO_VIGENTE";
    public const string NoExiste = "NO_EXISTE";
    public const string FueraDeRango = "FUERA_DE_RANGO";
}

public sealed record RegistroValido(
    string Campana,
    string NombreCompleto,
    string CorreoNormalizado,
    string Celular,
    DateOnly FechaNacimiento,
    bool Contacto,
    bool Correo,
    string VersionPolitica);

public static class RegistrarValidator
{
    public const int MaxNombre = 120;
    public const int MaxCorreo = 254;

    public static (IReadOnlyList<ErrorCampo> Errores, RegistroValido? Datos) Validar(
        RegistrarRequest r, DateOnly hoy, string versionVigente)
    {
        var errores = new List<ErrorCampo>();
        void Error(string campo, string codigo, string mensaje) => errores.Add(new(campo, codigo, mensaje));

        var campana = r.Campana?.Trim() ?? "";
        if (campana.Length == 0)
            Error("campana", CodigoError.Requerido, "La campaña es obligatoria");

        var nombre = Normalizacion.Texto(r.NombreCompleto ?? "");
        if (nombre.Length == 0)
            Error("nombreCompleto", CodigoError.Requerido, "El nombre completo es obligatorio");
        else if (nombre.Length > MaxNombre)
            Error("nombreCompleto", CodigoError.Longitud, $"El nombre completo admite máximo {MaxNombre} caracteres");
        else if (Normalizacion.TieneInvisibles(nombre))
            Error("nombreCompleto", CodigoError.Formato, "El nombre completo contiene caracteres de control o invisibles");

        var correo = Normalizacion.Correo(r.Correo ?? "");
        if (correo.Length == 0)
            Error("correo", CodigoError.Requerido, "El correo es obligatorio");
        else if (correo.Length > MaxCorreo)
            Error("correo", CodigoError.Longitud, $"El correo admite máximo {MaxCorreo} caracteres");
        else if (Normalizacion.TieneInvisibles(correo) || !Normalizacion.CorreoValido().IsMatch(correo))
            Error("correo", CodigoError.Formato, "El correo no tiene un formato válido");

        var celular = r.Celular ?? "";
        if (celular.Length == 0)
            Error("celular", CodigoError.Requerido, "El celular es obligatorio");
        else if (!Normalizacion.CelularValido().IsMatch(celular))
            Error("celular", CodigoError.Formato, "El celular debe tener 10 dígitos y empezar por 3");

        var textoFecha = r.FechaNacimiento?.Trim() ?? "";
        DateOnly nacimiento = default;
        if (textoFecha.Length == 0)
            Error("fechaNacimiento", CodigoError.Requerido, "La fecha de nacimiento es obligatoria");
        else if (!DateOnly.TryParseExact(textoFecha, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out nacimiento))
            Error("fechaNacimiento", CodigoError.Formato, "La fecha de nacimiento debe tener el formato AAAA-MM-DD");
        else if (nacimiento > hoy)
            Error("fechaNacimiento", CodigoError.FechaFutura, "La fecha de nacimiento no puede ser futura");
        else if (!Edad.EsMayor(nacimiento, hoy))
            Error("fechaNacimiento", CodigoError.MenorDeEdad, "La persona debe ser mayor de edad (18 años cumplidos)");
        else if (Edad.SuperaElMaximo(nacimiento, hoy))
            Error("fechaNacimiento", CodigoError.FueraDeRango, $"La fecha de nacimiento no es válida: la persona tendría más de {Edad.Maxima} años");

        if (r.Finalidades?.Contacto is null)
            Error("finalidades.CONTACTO", CodigoError.Requerido, "Indique si autoriza la finalidad CONTACTO");
        if (r.Finalidades?.Correo is null)
            Error("finalidades.CORREO", CodigoError.Requerido, "Indique si autoriza la finalidad CORREO");

        var version = r.VersionPolitica?.Trim() ?? "";
        if (version.Length == 0)
            Error("versionPolitica", CodigoError.Requerido, "La versión de la política es obligatoria");
        else if (version != versionVigente)
            Error("versionPolitica", CodigoError.VersionNoVigente, $"La versión de la política vigente es {versionVigente}");

        if (errores.Count > 0) return (errores, null);

        return (errores, new RegistroValido(campana, nombre, correo, celular, nacimiento,
            r.Finalidades!.Contacto!.Value, r.Finalidades.Correo!.Value, version));
    }
}

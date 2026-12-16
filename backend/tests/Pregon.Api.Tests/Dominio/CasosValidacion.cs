using System.Text.Json;
using System.Text.Json.Nodes;
using Pregon.Api.Tests.Integracion;

namespace Pregon.Api.Tests.Dominio;

public static class CasosValidacion
{
    public static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    private static readonly Lazy<JsonObject> Archivo = new(() =>
        JsonNode.Parse(File.ReadAllText(Rutas.Repositorio("casos-validacion.json")))!.AsObject());

    public static string VersionVigente => Archivo.Value["versionVigente"]!.GetValue<string>();

    public static IEnumerable<object[]> Todos() =>
        Archivo.Value["casos"]!.AsArray().Select(c => new object[] { c!["descripcion"]!.GetValue<string>() });

    public static Caso Obtener(string descripcion)
    {
        var caso = Archivo.Value["casos"]!.AsArray().Single(c => c!["descripcion"]!.GetValue<string>() == descripcion)!;
        var cuerpo = Archivo.Value["base"]!.DeepClone().AsObject();
        foreach (var (campo, valor) in caso["cambios"]!.AsObject())
        {
            if (valor is null) cuerpo.Remove(campo);
            else cuerpo[campo] = valor.DeepClone();
        }

        var hoy = DateOnly.Parse((caso["hoy"] ?? Archivo.Value["hoyPorDefecto"])!.GetValue<string>());
        var errores = caso["errores"]!.AsArray()
            .Select(e => ((string?)e!["campo"]!.GetValue<string>(), e["codigo"]!.GetValue<string>()))
            .ToList();
        var soloServidor = caso["soloServidor"]?.GetValue<bool>() ?? false;
        return new Caso(descripcion, cuerpo, hoy, errores, soloServidor);
    }

    public sealed record Caso(
        string Descripcion,
        JsonObject Cuerpo,
        DateOnly Hoy,
        IReadOnlyList<(string? Campo, string Codigo)> Errores,
        bool SoloServidor);
}

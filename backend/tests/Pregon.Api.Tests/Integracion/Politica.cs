using System.Text.Json.Nodes;

namespace Pregon.Api.Tests.Integracion;

public static class Politica
{
    private static readonly Lazy<string> VersionDeLaConfiguracion = new(() =>
        JsonNode.Parse(File.ReadAllText(Rutas.Repositorio("backend", "src", "Pregon.Api", "appsettings.json")))!
            ["Politica"]!["VersionVigente"]!.GetValue<string>());

    public static string Vigente => VersionDeLaConfiguracion.Value;

    public const string Anterior = "PT-2025-01";
}

using System.Text.Json.Serialization;

namespace Pregon.Api.Features.Prospectos.Registrar;

public sealed record RegistrarRequest(
    string? Campana,
    string? NombreCompleto,
    string? Correo,
    string? Celular,
    string? FechaNacimiento,
    FinalidadesRequest? Finalidades,
    string? VersionPolitica);

public sealed record FinalidadesRequest(
    [property: JsonPropertyName("CONTACTO")] bool? Contacto,
    [property: JsonPropertyName("CORREO")] bool? Correo);

public sealed record RegistrarResponse(string Id, string Campana, bool Contactable);

public sealed record ErrorCampo(string? Campo, string Codigo, string Mensaje);

public sealed record ErroresResponse(IReadOnlyList<ErrorCampo> Errores);

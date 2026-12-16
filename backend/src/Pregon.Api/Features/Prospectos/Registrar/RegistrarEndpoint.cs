using System.Text;
using System.Text.Json;

namespace Pregon.Api.Features.Prospectos.Registrar;

public static class RegistrarEndpoint
{
    public const string HeaderIdempotencia = "Idempotency-Key";
    public const int MaxClave = 100;
    public const string CampoCuerpo = "cuerpo";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static IEndpointRouteBuilder MapRegistrarProspecto(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/v1/prospectos", async (
            HttpContext http,
            RegistrarHandler handler,
            CancellationToken ct) =>
        {
            var clave = http.Request.Headers[HeaderIdempotencia].ToString();
            if (string.IsNullOrWhiteSpace(clave) || clave.Length > MaxClave)
                return Error(StatusCodes.Status400BadRequest, HeaderIdempotencia, "REQUERIDO",
                    $"El encabezado {HeaderIdempotencia} es obligatorio (máximo {MaxClave} caracteres)");

            if (!http.Request.HasJsonContentType())
                return Error(StatusCodes.Status415UnsupportedMediaType, CampoCuerpo, CodigoError.Formato,
                    "El cuerpo debe enviarse como application/json");

            var (request, error) = await LeerCuerpo(http.Request, ct);
            if (error is not null)
                return Results.Json(new ErroresResponse([error]), statusCode: StatusCodes.Status400BadRequest);

            var asesorId = http.User.FindFirst("sub")?.Value;

            var respuesta = await handler.Handle(request!, clave, asesorId, ct);
            return Results.Text(respuesta.Json, "application/json", Encoding.UTF8, respuesta.Status);
        });

        return app;
    }

    private static async Task<(RegistrarRequest? Request, ErrorCampo? Error)> LeerCuerpo(HttpRequest request, CancellationToken ct)
    {
        JsonDocument documento;
        try
        {
            documento = await JsonDocument.ParseAsync(request.Body, cancellationToken: ct);
        }
        catch (JsonException)
        {
            return (null, CuerpoIlegible());
        }

        using (documento)
        {
            if (documento.RootElement.ValueKind != JsonValueKind.Object)
                return (null, CuerpoIlegible());

            try
            {
                return (documento.RootElement.Deserialize<RegistrarRequest>(Json), null);
            }
            catch (JsonException ex)
            {
                var campo = CampoDesdeRuta(ex.Path);
                return (null, campo is null
                    ? CuerpoIlegible()
                    : new ErrorCampo(campo, CodigoError.Formato, $"El valor de {campo} no tiene el tipo esperado"));
            }
        }
    }

    private static ErrorCampo CuerpoIlegible() =>
        new(CampoCuerpo, CodigoError.Formato, "El cuerpo de la solicitud no es un objeto JSON válido");

    private static string? CampoDesdeRuta(string? ruta) =>
        ruta is null || !ruta.StartsWith("$.") ? null : ruta[2..];

    private static IResult Error(int status, string campo, string codigo, string mensaje) =>
        Results.Json(new ErroresResponse([new ErrorCampo(campo, codigo, mensaje)]), statusCode: status);
}

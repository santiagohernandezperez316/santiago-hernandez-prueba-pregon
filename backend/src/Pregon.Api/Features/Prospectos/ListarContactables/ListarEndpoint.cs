using Pregon.Api.Features.Prospectos.Registrar;

namespace Pregon.Api.Features.Prospectos.ListarContactables;

public static class ListarEndpoint
{
    public static IEndpointRouteBuilder MapListarContactables(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/v1/campanas/{campana}/prospectos", async (
            string campana,
            string? cursor,
            ListarHandler handler,
            CancellationToken ct) =>
        {
            DateTime? contactoEn = null;
            long? id = null;
            if (!string.IsNullOrEmpty(cursor))
            {
                if (!Cursor.TryDecodificar(cursor, out var en, out var ultimoId))
                    return Results.Json(new ErroresResponse([new("cursor", "FORMATO", "El cursor no es válido")]),
                        statusCode: StatusCodes.Status400BadRequest);
                contactoEn = en;
                id = ultimoId;
            }

            var pagina = await handler.Handle(campana, contactoEn, id, ct);
            return pagina is null
                ? Results.Json(new ErroresResponse([new("campana", "NO_EXISTE", "La campaña no existe")]),
                    statusCode: StatusCodes.Status404NotFound)
                : Results.Ok(pagina);
        });

        return app;
    }
}

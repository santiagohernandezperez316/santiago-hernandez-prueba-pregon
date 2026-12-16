using System.Text.Json;
using Microsoft.AspNetCore.Diagnostics;
using Npgsql;
using Pregon.Api.Features.Prospectos.Registrar;

namespace Pregon.Api.Infraestructura;

public static class ManejoErrores
{
    public const string CodigoErrorInterno = "ERROR_INTERNO";
    public const string MensajeErrorInterno = "Ocurrió un error interno. Intente de nuevo; si persiste, informe a soporte.";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static IApplicationBuilder UseManejoErrores(this IApplicationBuilder app) =>
        app.UseExceptionHandler(manejador => manejador.Run(ctx =>
            EsTiempoAgotado(ctx.Features.Get<IExceptionHandlerFeature>()?.Error)
                ? EscribirAsync(ctx, StatusCodes.Status504GatewayTimeout, Presupuesto.CodigoTiempoAgotado, Presupuesto.MensajeTiempoAgotado)
                : EscribirAsync(ctx, StatusCodes.Status500InternalServerError, CodigoErrorInterno, MensajeErrorInterno)));

    public static Task EscribirAsync(HttpContext ctx, int status, string codigo, string mensaje)
    {
        ctx.Response.StatusCode = status;
        ctx.Response.Headers.CacheControl = "no-store";
        ctx.Response.ContentType = "application/json; charset=utf-8";
        var cuerpo = new ErroresResponse([new ErrorCampo(null, codigo, mensaje)]);
        return ctx.Response.WriteAsync(JsonSerializer.Serialize(cuerpo, Json));
    }

    private static bool EsTiempoAgotado(Exception? error) =>
        error is TimeoutException or NpgsqlException { InnerException: TimeoutException };
}

using Dapper;
using Microsoft.Extensions.Options;
using Npgsql;

namespace Pregon.Api.Infraestructura;

public sealed class PoliticaOptions
{
    public const string Seccion = "Politica";
    public string VersionVigente { get; set; } = "";
}

public sealed class VerificacionPolitica(NpgsqlDataSource db, IOptions<PoliticaOptions> politica) : IHostedService
{
    public async Task StartAsync(CancellationToken ct)
    {
        var version = politica.Value.VersionVigente;
        if (string.IsNullOrWhiteSpace(version))
            throw new InvalidOperationException($"La API no arranca sin {PoliticaOptions.Seccion}:VersionVigente.");

        await using var conexion = await db.OpenConnectionAsync(ct);
        var existe = await conexion.ExecuteScalarAsync<bool>(new CommandDefinition(
            "SELECT EXISTS (SELECT 1 FROM politica WHERE version = @version)", new { version }, cancellationToken: ct));
        if (!existe)
            throw new InvalidOperationException(
                $"La API no arranca: la versión vigente de la política ({version}) no existe en la tabla politica. " +
                "Cargue primero la versión en la BD y después cambie Politica:VersionVigente.");
    }

    public Task StopAsync(CancellationToken ct) => Task.CompletedTask;
}

public static class Configuracion
{
    public static IServiceCollection AddPersistencia(this IServiceCollection services)
    {
        services.AddSingleton(sp =>
        {
            var configuracion = sp.GetRequiredService<IConfiguration>();
            var cadena = new NpgsqlConnectionStringBuilder(configuracion.GetConnectionString("Pregon")
                ?? throw new InvalidOperationException("Falta ConnectionStrings:Pregon"));
            if (string.IsNullOrEmpty(cadena.Password))
                cadena.Password = configuracion["PREGON_APP_PASSWORD"] is { Length: > 0 } clave
                    ? clave
                    : throw new InvalidOperationException(
                        "Falta la contraseña de pregon_app: defina PREGON_APP_PASSWORD (en desarrollo, en .env: cp .env.example .env) " +
                        "o inclúyala en ConnectionStrings__Pregon.");
            return NpgsqlDataSource.Create(cadena.ConnectionString);
        });
        return services;
    }

    public static IApplicationBuilder UseEncabezadosDeRespuesta(this IApplicationBuilder app) =>
        app.Use(async (ctx, next) =>
        {
            ctx.Response.OnStarting(() =>
            {
                ctx.Response.Headers.CacheControl = "no-store";
                ctx.Response.Headers.XContentTypeOptions = "nosniff";
                return Task.CompletedTask;
            });
            await next();
        });
}

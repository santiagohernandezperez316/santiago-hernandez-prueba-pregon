using Npgsql;

namespace Pregon.Api.Infraestructura;

public sealed class PoliticaOptions
{
    public const string Seccion = "Politica";
    public string VersionVigente { get; set; } = "";
}

public static class Configuracion
{
    public static IServiceCollection AddPersistencia(this IServiceCollection services)
    {
        services.AddSingleton(sp =>
        {
            var cadena = sp.GetRequiredService<IConfiguration>().GetConnectionString("Pregon")
                ?? throw new InvalidOperationException("Falta ConnectionStrings:Pregon");
            return NpgsqlDataSource.Create(cadena);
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

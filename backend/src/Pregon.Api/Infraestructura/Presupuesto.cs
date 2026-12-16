using Microsoft.AspNetCore.Http.Timeouts;

namespace Pregon.Api.Infraestructura;

public static class Presupuesto
{
    public const string Clave = "Api:PresupuestoSegundos";
    public const double SegundosPorDefecto = 5;
    public const string CodigoTiempoAgotado = "TIEMPO_AGOTADO";
    public const string MensajeTiempoAgotado = "El servidor no respondió a tiempo. Reintente en unos segundos.";

    public static IServiceCollection AddPresupuestoApi(this IServiceCollection services, IConfiguration configuracion)
    {
        var segundos = configuracion.GetValue(Clave, SegundosPorDefecto);
        if (segundos <= 0)
            throw new InvalidOperationException($"{Clave} debe ser mayor que cero");

        services.AddRequestTimeouts(o => o.DefaultPolicy = new RequestTimeoutPolicy
        {
            Timeout = TimeSpan.FromSeconds(segundos),
            TimeoutStatusCode = StatusCodes.Status504GatewayTimeout,
            WriteTimeoutResponse = ctx => ManejoErrores.EscribirAsync(ctx,
                StatusCodes.Status504GatewayTimeout, CodigoTiempoAgotado, MensajeTiempoAgotado),
        });
        return services;
    }

    public static IApplicationBuilder UsePresupuestoApi(this IApplicationBuilder app) => app.UseRequestTimeouts();
}

namespace Pregon.Api.Dominio;

public static class HoraColombia
{
    public static readonly TimeSpan OffsetFijo = TimeSpan.FromHours(-5);

    public static readonly TimeZoneInfo Zona = Resolver();

    private static TimeZoneInfo Resolver()
    {
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById("America/Bogota");
        }
        catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException)
        {
            return TimeZoneInfo.CreateCustomTimeZone("America/Bogota (fijo -05:00)", OffsetFijo,
                "Colombia", "Colombia");
        }
    }

    public static DateTimeOffset Convertir(DateTimeOffset instante) => TimeZoneInfo.ConvertTime(instante, Zona);

    public static DateOnly Fecha(DateTimeOffset instante) => DateOnly.FromDateTime(Convertir(instante).DateTime);
}

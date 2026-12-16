namespace Pregon.Api.Infraestructura;

public static class ArchivoEnv
{
    // Solo para Development: carga el .env de la raíz del repositorio (credenciales locales, no versionado).
    // Las claves que ya vienen de otra fuente (variables de entorno, línea de comandos) no se reemplazan.
    public static IConfigurationBuilder AddArchivoEnv(this IConfigurationManager configuracion, string desde)
    {
        var ruta = Buscar(desde);
        if (ruta is null) return configuracion;

        var valores = new Dictionary<string, string?>();
        foreach (var linea in File.ReadAllLines(ruta))
        {
            var texto = linea.Trim();
            if (texto.Length == 0 || texto.StartsWith('#')) continue;
            var igual = texto.IndexOf('=');
            if (igual <= 0) continue;
            var clave = texto[..igual].Trim();
            var valor = texto[(igual + 1)..].Trim().Trim('"');
            if (configuracion[clave] is null) valores[clave] = valor;
        }
        return configuracion.AddInMemoryCollection(valores);
    }

    private static string? Buscar(string desde)
    {
        for (var dir = new DirectoryInfo(desde); dir is not null; dir = dir.Parent)
        {
            var ruta = Path.Combine(dir.FullName, ".env");
            if (File.Exists(ruta)) return ruta;
        }
        return null;
    }
}

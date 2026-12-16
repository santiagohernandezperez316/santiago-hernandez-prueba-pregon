using System.Buffers.Text;
using System.Globalization;
using System.Text;

namespace Pregon.Api.Features.Prospectos.ListarContactables;

public static class Cursor
{
    public static string Codificar(DateTime contactoEnUtc, long id)
    {
        var micros = (contactoEnUtc - DateTime.UnixEpoch).Ticks / 10;
        return Base64Url.EncodeToString(Encoding.UTF8.GetBytes($"{micros}|{id}"));
    }

    public static bool TryDecodificar(string texto, out DateTime contactoEnUtc, out long id)
    {
        contactoEnUtc = default;
        id = default;
        try
        {
            var partes = Encoding.UTF8.GetString(Base64Url.DecodeFromChars(texto)).Split('|');
            if (partes.Length != 2
                || !long.TryParse(partes[0], NumberStyles.None, CultureInfo.InvariantCulture, out var micros)
                || !long.TryParse(partes[1], NumberStyles.None, CultureInfo.InvariantCulture, out id)
                || micros > (DateTime.MaxValue - DateTime.UnixEpoch).Ticks / 10)
                return false;
            contactoEnUtc = DateTime.SpecifyKind(DateTime.UnixEpoch.AddTicks(micros * 10), DateTimeKind.Utc);
            return true;
        }
        catch (FormatException)
        {
            return false;
        }
    }
}

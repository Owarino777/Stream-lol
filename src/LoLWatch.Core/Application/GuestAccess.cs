using System.Globalization;

namespace LoLWatch.Core.Application;

public static class GuestAccess
{
    public const string ExpiredCode = "guest_expired";
    public const string ExpiredMessage = "Code d'accès expiré. Demande un nouveau code à l'organisateur.";

    // Both the Secret and the access code must carry an explicit UTC instant.
    public static bool TryParseExpiry(string? text, out DateTimeOffset expiresAt)
    {
        expiresAt = default;
        return text is not null && (text.EndsWith('Z') || text.EndsWith("+00:00", StringComparison.Ordinal))
            && DateTimeOffset.TryParseExact(text, ["yyyy-MM-dd'T'HH:mm:ssK", "yyyy-MM-dd'T'HH:mm:ss.FFFFFFFK"],
                CultureInfo.InvariantCulture, DateTimeStyles.None, out expiresAt)
            && expiresAt.Offset == TimeSpan.Zero;
    }
}

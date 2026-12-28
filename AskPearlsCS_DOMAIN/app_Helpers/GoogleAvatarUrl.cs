using System;
using System.Linq;

namespace AskPearlsCS_DOMAIN.app_Helpers;

/// <summary>Accept only bounded HTTPS picture URLs from Google's image domain.</summary>
public static class GoogleAvatarUrl
{
    public const int MaxLength = 2048;

    public static string? Normalize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var text = value.Trim();
        if (text.Length > MaxLength || text.Any(char.IsControl) ||
            text.Any(char.IsWhiteSpace) || text.Contains('\\') ||
            !Uri.TryCreate(text, UriKind.Absolute, out var uri) ||
            uri.Scheme != Uri.UriSchemeHttps || !uri.IsDefaultPort ||
            uri.UserInfo.Length != 0 || uri.Fragment.Length != 0)
            return null;

        var host = uri.IdnHost;
        if (!host.Equals("googleusercontent.com", StringComparison.OrdinalIgnoreCase) &&
            !host.EndsWith(".googleusercontent.com", StringComparison.OrdinalIgnoreCase))
            return null;

        var normalized = uri.AbsoluteUri;
        return normalized.Length <= MaxLength ? normalized : null;
    }
}

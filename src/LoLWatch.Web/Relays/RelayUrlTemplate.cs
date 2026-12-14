using System.Net;

namespace LoLWatch.Web.Relays;

public sealed class RelayUrlTemplate
{
    private readonly string _template;

    public RelayUrlTemplate(string? template)
    {
        const string example = "192.0.2.1";
        if (template is null || !template.Contains("{ip}", StringComparison.Ordinal)
            || !Uri.TryCreate(template.Replace("{ip}", example), UriKind.Absolute, out var uri)
            || !uri.IsWellFormedOriginalString() || uri.Scheme != Uri.UriSchemeHttps
            || !uri.Host.Contains(example, StringComparison.Ordinal)
            || uri.UserInfo.Length != 0 || uri.AbsolutePath != "/" || uri.Query.Length != 0 || uri.Fragment.Length != 0)
            throw new InvalidOperationException("RELAY_URL_TEMPLATE doit être une origine HTTPS avec {ip} dans l’hôte, sans chemin ni identifiants.");
        _template = template;
    }

    public Uri ForAddress(IPAddress address) => new(_template.Replace("{ip}", address.ToString()));
}

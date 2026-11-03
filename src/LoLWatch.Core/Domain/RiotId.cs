namespace LoLWatch.Core.Domain;

public sealed record RiotId
{
    public string GameName { get; }
    public string TagLine { get; }

    private RiotId(string gameName, string tagLine)
    {
        GameName = gameName;
        TagLine = tagLine;
    }

    public static RiotId Parse(string value)
    {
        var parts = value.Trim().Split('#');
        if (parts.Length != 2 || parts.Any(part => string.IsNullOrWhiteSpace(part))
            || value.Any(char.IsControl) || value.Length > 200)
            throw new AgentException("Saisis le Riot ID au format Pseudo#TAG, sans retour à la ligne.");

        return new RiotId(parts[0].Trim(), parts[1].Trim());
    }

    public override string ToString() => $"{GameName}#{TagLine}";
}

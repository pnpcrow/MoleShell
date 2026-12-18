namespace MoleShell.Automation;

/// <summary>
/// The complete public activation syntax. An event can select a configured action
/// but no part of its name is ever interpreted as shell input.
/// </summary>
public static class NamedEvent
{
    private const string Prefix = "moleshell://event/";

    public static bool TryParse(string[] args, out string name)
    {
        name = string.Empty;
        var candidate = args switch
        {
            ["--event", var value] => value,
            [string uri] when uri.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase)
                => uri[Prefix.Length..],
            _ => null
        };

        // Validate the raw suffix. URL decoding, query/fragment splitting and
        // resolving ".." would all change which names a caller can activate.
        if (candidate is null || !IsValid(candidate))
            return false;

        name = candidate;
        return true;
    }

    internal static bool IsValid(string name) =>
        name.Length is > 0 and <= 64 &&
        char.IsAsciiLetterOrDigit(name[0]) &&
        name.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '_');

    public static bool Matches(string configured, string name) =>
        !string.IsNullOrEmpty(configured) && configured.Equals(name, StringComparison.OrdinalIgnoreCase);
}

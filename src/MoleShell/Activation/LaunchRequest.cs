using MoleShell.Automation;

namespace MoleShell.Activation;

public sealed record LaunchRequest(bool Show, string? Event)
{
    public static LaunchRequest? Parse(string[] args) => args switch
    {
        [] => new(true, null),
        ["--background"] => new(false, null),
        _ => NamedEvent.TryParse(args, out var name) ? new(false, name) : null
    };
}

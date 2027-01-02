namespace IIIF.Manifests.Serializer.Mcp;

/// <summary>
///     What the user allows the server to reach. It is set where the server is started and never by a tool, because the assistant may
///     be following instructions from a document that it read.
/// </summary>
internal sealed record ServerOptions(string? Folder = null, bool AllowPrivateHosts = false)
{
    public const string Help = """
        An MCP server for IIIF manifests. An assistant starts it and talks to it over standard input and output.

        Options:
          --folder <path>         Let the assistant read .json files in this folder and create new ones there.
          --allow-private-hosts   Also load addresses on this computer and in the local network, and use the system's proxy.
          --version               Print the version.
          --help                  Print this text.
        """;

    /// <exception cref="ArgumentException">An option is unknown or incomplete, or the folder doesn't exist.</exception>
    public static ServerOptions Parse(IReadOnlyList<string> args)
    {
        var options = new ServerOptions();
        for (var i = 0; i < args.Count; i++)
            options = args[i] switch
            {
                "--folder" when i + 1 < args.Count => options with { Folder = FullPath(args[++i]) },
                "--folder" => throw new ArgumentException("--folder needs a path."),
                "--allow-private-hosts" => options with { AllowPrivateHosts = true },
                _ => throw new ArgumentException($"Unknown option '{args[i]}'.")
            };

        return options;
    }

    private static string FullPath(string folder)
    {
        return Directory.Exists(folder) ? Path.GetFullPath(folder) : throw new ArgumentException($"The folder '{folder}' doesn't exist.");
    }
}

// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using Microsoft.Extensions.Configuration;

namespace PowerSharp.AgentServer;

/// <summary>
/// Where the settings come from, the later before the earlier: <c>appsettings.json</c> next to the application, the file of <c>--config</c>, variables of the environment that
/// begin with <c>POWERSHARP_AGENT_SERVER_</c>, and the command line. Every user of a machine can see command lines, so none of the secrets has a switch.
/// </summary>
internal static class ServerConfiguration
{
    internal const string EnvironmentPrefix = "POWERSHARP_AGENT_SERVER_";

    internal const string Help = """
        PowerSharp agent server

          --config <file>       A JSON file with settings.
          --urls <addresses>    Where to listen, with ';' between them. Default: http://127.0.0.1:5180
          --data <directory>    Where decks, threads and files are kept.
          --web <directory>     The built web app.
          --templates <directory>
                                Decks that a new workspace can start from.
          --export-schemas <directory>
                                Write the JSON Schemas of the REST API, the state and the questions, and end.
          --principal-data <ID> List what is stored for one principal, and end. The ID is the one in
                                principals/*/principal.json of the data directory; it is "local" for a server without
                                bearer tokens. The server must not be running.
          --delete-all-of-it    With --principal-data: delete everything that it lists. This cannot be undone.
          --version             Show the version.
          --help                Show this text.

        Every setting can also be a variable of the environment, such as POWERSHARP_AGENT_SERVER_Model__Key.
        Secrets (Model:Key, Tls:CertificatePassword) are taken from there or from a file, and never from the command line.
        """;

    private static readonly Dictionary<string, string> s_switches = new(StringComparer.Ordinal)
    {
        ["--urls"] = "Urls",
        ["--data"] = "DataRoot",
        ["--web"] = "WebRoot",
        ["--templates"] = "Templates",
        ["--config"] = string.Empty,
    };

    internal static IConfiguration Read(string[] args)
    {
        (Dictionary<string, string?> values, string? file) = Parse(args);
        var builder = new ConfigurationBuilder();
        _ = builder.AddJsonFile(Path.Combine(AppContext.BaseDirectory, "appsettings.json"), optional: true, reloadOnChange: false);
        if (file is not null)
        {
            _ = builder.AddJsonFile(Path.GetFullPath(file), optional: false, reloadOnChange: false);
        }

        _ = builder.AddEnvironmentVariables(EnvironmentPrefix).AddInMemoryCollection(values);
        try
        {
            return builder.Build();
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            // The text of the exception can show the line that is wrong.
            throw new ServerConfigurationException("The settings cannot be read: a file is missing or is not JSON.");
        }
    }

    private static (Dictionary<string, string?> Values, string? File) Parse(string[] args)
    {
        var values = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        string? file = null;
        for (int i = 0; i < args.Length; i++)
        {
            int equals = args[i].IndexOf('=', StringComparison.Ordinal);
            string name = equals < 0 ? args[i] : args[i][..equals];
            if (!s_switches.TryGetValue(name, out string? key))
            {
                // Not repeated: somebody may have tried to give a key this way.
                throw new ServerConfigurationException("The command line has a switch that the server does not know. '--help' lists them.");
            }

            string? value = equals >= 0 ? args[i][(equals + 1)..] : i + 1 < args.Length ? args[++i] : null;
            if (string.IsNullOrWhiteSpace(value))
            {
                throw new ServerConfigurationException("'" + name + "' needs a value.");
            }

            if (key.Length == 0)
            {
                file = value;
            }
            else
            {
                values[key] = value;
            }
        }

        return (values, file);
    }
}

// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Agents;

namespace PowerSharp.AgentServer.Cli;

/// <summary>
/// Shows the operator what the server has stored for one principal, and deletes it (FR-AGT-369). Without the flag it only lists. While the server runs, it holds the lock of the data root, and
/// the command refuses.
/// </summary>
internal static class PrincipalDataCommand
{
    internal const string Switch = "--principal-data";
    internal const string ConfirmSwitch = "--delete-all-of-it";
    private const int Failed = 2;

    internal static bool IsAsked(string[] args)
    {
        return args.Any(static arg => arg == ConfirmSwitch || arg == Switch || arg.StartsWith(Switch + "=", StringComparison.Ordinal));
    }

    /// <summary>Runs the command.</summary>
    /// <returns>The exit code: 0, or 2 when nothing was done or something is left.</returns>
    internal static int Run(string[] args, TextWriter output, TextWriter error)
    {
        try
        {
            (string id, bool isConfirmed, string[] settings) = Parse(args);
            string dataRoot = ServerOptionsReader.Read(ServerConfiguration.Read(settings)).DataRoot;
            using var storage = PrincipalStorage.Open(dataRoot, new Principal(id));
            IReadOnlyList<PrincipalStorageFile> files = storage.ListFiles();
            if (files.Count == 0)
            {
                output.WriteLine("Nothing is stored for this principal in " + dataRoot);
                return 0;
            }

            output.WriteLine("In " + dataRoot + ":");
            foreach (PrincipalStorageFile file in files)
            {
                output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{(file.IsLink ? "link" : file.Bytes),12}  {file.Path}"));
            }

            string sum = string.Create(CultureInfo.InvariantCulture, $"{files.Count} {(files.Count == 1 ? "file" : "files")}, {files.Sum(static file => file.Bytes)} bytes");
            if (!isConfirmed)
            {
                output.WriteLine(sum + ". Nothing was deleted. Add " + ConfirmSwitch + " to delete all of it, which cannot be undone.");
                return 0;
            }

            storage.Delete();
            output.WriteLine(sum + " deleted. Backups, logs and files that were downloaded are not touched.");
            return 0;
        }
        catch (ServerConfigurationException exception)
        {
            error.WriteLine(exception.Message);
            return Failed;
        }
        catch (AgentHostException exception)
        {
            error.WriteLine(exception.Message);
            return Failed;
        }
    }

    private static (string Id, bool IsConfirmed, string[] Settings) Parse(string[] args)
    {
        string? id = null;
        bool isConfirmed = false;
        var settings = new List<string>();
        for (int i = 0; i < args.Length; i++)
        {
            if (args[i] == ConfirmSwitch)
            {
                isConfirmed = true;
            }
            else if (args[i] == Switch || args[i].StartsWith(Switch + "=", StringComparison.Ordinal))
            {
                string? value = args[i].Length > Switch.Length ? args[i][(Switch.Length + 1)..] : i + 1 < args.Length ? args[++i] : null;

                // Somebody who forgets the ID must not ask for the data of a principal with the name of the next switch.
                if (id is not null || string.IsNullOrWhiteSpace(value) || (args[i] == value && value.StartsWith("--", StringComparison.Ordinal)))
                {
                    throw new ServerConfigurationException("'" + Switch + "' needs the ID of one principal. An ID that begins with '--' is given as " + Switch + "=<ID>.");
                }

                id = value;
            }
            else
            {
                settings.Add(args[i]);

                // The value of another switch is no switch of this command.
                if (!args[i].Contains('=', StringComparison.Ordinal) && i + 1 < args.Length)
                {
                    settings.Add(args[++i]);
                }
            }
        }

        if (id is null)
        {
            throw new ServerConfigurationException("'" + ConfirmSwitch + "' belongs to '" + Switch + " <ID>'.");
        }

        return id.Length <= Principal.MaxIdLength
            ? (id, isConfirmed, [.. settings])
            : throw new ServerConfigurationException("The ID is longer than that of any principal.");
    }
}

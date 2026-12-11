// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Eng.Commands;

namespace PowerSharp.Eng;

/// <summary>
/// Finds the subcommand named by the first argument and runs it. Later tasks of epic E02 replace the
/// <see cref="NotImplementedCommand"/> entries by real commands without changing this class.
/// </summary>
internal sealed class CommandDispatcher
{
    private readonly SortedDictionary<string, Command> _commands = new(StringComparer.Ordinal);

    public CommandDispatcher(IEnumerable<Command> commands)
    {
        foreach (Command command in commands)
        {
            _commands.Add(command.Name, command);
        }
    }

    public IEnumerable<Command> Commands => _commands.Values;

    /// <summary>The dispatcher with every command of the epic registered.</summary>
    public static CommandDispatcher CreateDefault()
    {
        return new CommandDispatcher(
        [
            new CheckSourcesCommand(),
            new NotImplementedCommand("audit-deps", "audit the runtime dependency closure of every library against the allow-list", "T02.02.03"),
            new NotImplementedCommand("verify-packages", "check the content of every .nupkg against its package layout", "T02.06.06"),
            new NotImplementedCommand("lint-workflows", "check GitHub workflows for permissions and pinned actions", "T02.03.03"),
            new NotImplementedCommand("compare-packages", "compare two pack runs for byte-identical packages", "T02.06.07"),
            new NotImplementedCommand("sbom-convert", "convert an SPDX SBOM to CycloneDX", "T02.06.04"),
            new NotImplementedCommand("measure", "write build-time and size measurements", "T02.09.01"),
        ]);
    }

    /// <summary>Runs the command named by <c>args[0]</c> and returns the process exit code.</summary>
    public int Run(IReadOnlyList<string> args, TextWriter output, TextWriter error)
    {
        if (args.Count == 0)
        {
            WriteUsage(error);
            return Command.ExitUsage;
        }

        string name = args[0];
        if (name is "help" or "--help" or "-h" or "-?")
        {
            WriteUsage(output);
            return Command.ExitOk;
        }

        if (name == "--version")
        {
            output.WriteLine(typeof(CommandDispatcher).Assembly.GetName().Version?.ToString() ?? "0.0.0.0");
            return Command.ExitOk;
        }

        if (!_commands.TryGetValue(name, out Command? command))
        {
            error.WriteLine($"powersharp-eng: unknown command '{name}'");
            WriteUsage(error);
            return Command.ExitUsage;
        }

        List<string> rest = [];
        for (int i = 1; i < args.Count; i++)
        {
            rest.Add(args[i]);
        }

        return command.Run(rest, output, error);
    }

    private void WriteUsage(TextWriter writer)
    {
        writer.WriteLine("usage: powersharp-eng <command> [arguments]");
        writer.WriteLine();
        writer.WriteLine("commands:");
        foreach (Command command in _commands.Values)
        {
            writer.WriteLine($"  {command.Name,-18} {command.Summary}");
        }

        writer.WriteLine();
        writer.WriteLine("exit codes: 0 success, 1 findings reported, 2 usage error or command not implemented yet");
    }
}

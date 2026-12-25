// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace PowerSharp.Mcp.Tool;

/// <summary>The arguments of the program (FR-AIS-140): <c>--name value</c> or <c>--name=value</c>.</summary>
internal sealed class CommandLine
{
    internal const string Help = """
        powersharp-mcp: an MCP server that creates, reads, edits, checks, draws and exports presentations.

        Usage: powersharp-mcp [options]

          --transport <stdio|http>  How clients reach the server. Default: stdio, for the program that started it.
          --allow-root <directory>  A directory in which decks can be opened and saved. Can be given several times.
                                    Default: the current directory; http needs the option or allowedRoots of the file.
          --bind <address>          The address for http, or localhost. Default: 127.0.0.1. An address that other
                                    computers can reach needs authorization and TLS, which are set in the file.
          --port <number>           The port for http. Default: 8931. 0 takes a free one.
          --config <file>           A JSON file with settings. The command line goes before it; directories add up.

        Limits:
          --limits <preset>         untrusted (default), server or trusted-desktop: the limits for the content of files.
          --max-open-decks <n>      Default: 8.
          --max-file-size <size>    Bytes, or a number with KB, MB or GB. Default: 512MB.
          --max-render-pixels <n>   Default: 16000000.
          --max-result-tokens <n>   Default: 16000.
          --call-timeout <seconds>  Default: 60.
          --idle-timeout <seconds>  When a deck is closed that nobody uses. Default: 1800.

        Safety:
          --approval <mode>         What happens to destructive calls when the client cannot ask a person.
                                    ask (default): they go on for a client on this computer, which is the one to ask,
                                    and are refused for others. allow: they go on. deny: they are refused.
          --allow-overwrite         Files may be replaced when nobody can be asked.
          --audit-log <file>        Write a line for each call that changes a deck or writes a file.

          --print-config            Print the settings that would be used, and end.
          --version                 Print the version, and end.
          --help                    Print this text, and end.

        On stdio only messages of the protocol go to standard output. Everything else goes to standard error.
        """;

    private const string Hint = " '--help' lists the options.";

    private static readonly HashSet<string> s_withValue = new(StringComparer.Ordinal)
    {
        "--transport", "--allow-root", "--bind", "--port", "--config", "--limits", "--max-open-decks", "--max-file-size", "--max-render-pixels", "--max-result-tokens",
        "--call-timeout", "--idle-timeout", "--approval", "--audit-log",
    };

    private static readonly HashSet<string> s_flags = new(StringComparer.Ordinal) { "--allow-overwrite", "--print-config", "--version", "--help" };

    private readonly Dictionary<string, string> _values = new(StringComparer.Ordinal);
    private readonly List<string> _roots = [];

    private CommandLine()
    {
    }

    /// <summary>Reads the arguments.</summary>
    /// <exception cref="ToolException">The arguments are not valid.</exception>
    internal static CommandLine Parse(IReadOnlyList<string> args)
    {
        var line = new CommandLine();
        for (int i = 0; i < args.Count; i++)
        {
            int equals = args[i].IndexOf('=', StringComparison.Ordinal);
            string name = equals < 0 ? args[i] : args[i][..equals];
            if (s_flags.Contains(name))
            {
                line._values[name] = equals < 0 ? string.Empty : throw new ToolException("The option " + name + " has no value.");
                continue;
            }

            if (!s_withValue.Contains(name))
            {
                // Not repeated: somebody may have tried to give a secret this way.
                throw new ToolException("The command line has an option that the program does not know." + Hint);
            }

            string? value = equals >= 0 ? args[i][(equals + 1)..] : i + 1 < args.Count && !IsOption(args[i + 1]) ? args[++i] : null;
            if (string.IsNullOrWhiteSpace(value))
            {
                throw new ToolException("The option " + name + " needs a value.");
            }

            if (name == "--allow-root")
            {
                line._roots.Add(value);
            }
            else if (!line._values.TryAdd(name, value))
            {
                throw new ToolException("The option " + name + " is there more than once.");
            }
        }

        return line;
    }

    /// <summary>Gets whether an option is there.</summary>
    internal bool Has(string name)
    {
        return _values.ContainsKey(name);
    }

    /// <summary>Gives the settings of the file and the command line over the defaults.</summary>
    /// <exception cref="ToolException">A setting is not valid.</exception>
    internal ToolSettings Read(string currentDirectory)
    {
        var settings = new ToolSettings();
        if (_values.TryGetValue("--config", out string? file))
        {
            settings = ConfigurationFile.Apply(Path.GetFullPath(file, currentDirectory), settings);
        }

        settings = settings with
        {
            Transport = Word("--transport", Names.TransportOf, "stdio or http") ?? settings.Transport,
            AllowedRoots = _roots.Count == 0 ? settings.AllowedRoots : [.. settings.AllowedRoots ?? [], .. _roots.Select(root => Path.GetFullPath(root, currentDirectory))],
            Approval = Word("--approval", Names.ApprovalOf, "ask, allow or deny") ?? settings.Approval,
            AllowOverwrite = Has("--allow-overwrite") || settings.AllowOverwrite,
            AuditLog = _values.TryGetValue("--audit-log", out string? log) ? Path.GetFullPath(log, currentDirectory) : settings.AuditLog,
            Preset = Word("--limits", Names.PresetOf, "untrusted, server or trusted-desktop") ?? settings.Preset,
            Limits = settings.Limits with
            {
                MaxOpenDecks = (int)(Number("--max-open-decks", 1, 10_000) ?? settings.Limits.MaxOpenDecks),
                MaxFileBytes = Size("--max-file-size", 1024, 1L << 40) ?? settings.Limits.MaxFileBytes,
                MaxRenderPixels = Number("--max-render-pixels", 10_000, 1_000_000_000) ?? settings.Limits.MaxRenderPixels,
                MaxResultTokens = (int)(Number("--max-result-tokens", 256, 10_000_000) ?? settings.Limits.MaxResultTokens),
                CallTimeout = Number("--call-timeout", 1, 86_400) is { } call ? TimeSpan.FromSeconds(call) : settings.Limits.CallTimeout,
                DeckIdleTimeout = Number("--idle-timeout", 1, 2_592_000) is { } idle ? TimeSpan.FromSeconds(idle) : settings.Limits.DeckIdleTimeout,
            },
            Http = settings.Http with
            {
                Bind = _values.GetValueOrDefault("--bind") ?? settings.Http.Bind,
                Port = (int)(Number("--port", 0, 65_535) ?? settings.Http.Port),
            },
        };

        // Somebody who names a port expects one to open.
        return settings.Transport == TransportKind.Stdio && (Has("--bind") || Has("--port"))
            ? throw new ToolException("The options --bind and --port need --transport http.")
            : settings;
    }

    private static bool IsOption(string argument)
    {
        return argument.StartsWith("--", StringComparison.Ordinal);
    }

    private T? Word<T>(string name, Func<string, T?> read, string choices)
        where T : struct
    {
        return !_values.TryGetValue(name, out string? value) ? null : read(value) ?? throw new ToolException("The option " + name + " takes " + choices + ".");
    }

    private long? Number(string name, long min, long max)
    {
        return !_values.TryGetValue(name, out string? value) ? null
            : long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out long number) && number >= min && number <= max ? number
            : throw new ToolException(string.Create(CultureInfo.InvariantCulture, $"The option {name} takes a whole number from {min} to {max}."));
    }

    private long? Size(string name, long min, long max)
    {
        if (!_values.TryGetValue(name, out string? value))
        {
            return null;
        }

        (string Unit, long Bytes)[] units = [("KB", 1L << 10), ("MB", 1L << 20), ("GB", 1L << 30)];
        (string unit, long bytes) = units.FirstOrDefault(item => value.EndsWith(item.Unit, StringComparison.OrdinalIgnoreCase), (Unit: string.Empty, Bytes: 1L));
        return long.TryParse(value.AsSpan(0, value.Length - unit.Length), NumberStyles.None, CultureInfo.InvariantCulture, out long number) && number <= max / bytes && number * bytes >= min
            ? number * bytes
            : throw new ToolException("The option " + name + " takes a number of bytes, or a number with KB, MB or GB, from 1KB to 1024GB.");
    }
}

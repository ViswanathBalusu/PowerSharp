// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Eng.Commands;

/// <summary>One subcommand of <c>powersharp-eng</c>.</summary>
internal abstract class Command
{
    /// <summary>Exit code of a successful run.</summary>
    public const int ExitOk = 0;

    /// <summary>Exit code when the command ran and found problems in the checked material.</summary>
    public const int ExitFindings = 1;

    /// <summary>Exit code for usage errors, unreadable input and subcommands that are not implemented yet.</summary>
    public const int ExitUsage = 2;

    /// <summary>The subcommand name as typed on the command line.</summary>
    public abstract string Name { get; }

    /// <summary>One line for the command list of <c>powersharp-eng help</c>.</summary>
    public abstract string Summary { get; }

    /// <summary>Runs the command. <paramref name="args"/> excludes the command name.</summary>
    public abstract int Run(IReadOnlyList<string> args, TextWriter output, TextWriter error);
}

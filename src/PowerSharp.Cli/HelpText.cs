// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;
using System.Text;
using PowerSharp.Cli.Commands;
using PowerSharp.Cli.Parsing;

namespace PowerSharp.Cli;

/// <summary>Writes the help from the tables of commands and options.</summary>
internal static class HelpText
{
    /// <summary>The help of the program.</summary>
    public static string Of(CommandTable table)
    {
        var text = new StringBuilder("Converts, inspects, renders, checks and edits presentations.\n\nUsage: powersharp <command> <arguments> [options]\n\nCommands:\n");
        int width = table.Commands.Max(static command => command.Name.Length);
        foreach (CommandSpec command in table.Commands)
        {
            _ = text.Append("  ").Append(command.Name.PadRight(width + 2)).Append(command.Summary).Append('\n');
        }

        Append(text, "Options of every command", GlobalOptions.Specs);
        return text.Append(
            "\nExit codes: 0 success, 1 findings or a rejected batch, 2 usage, 3 input, 4 password, 5 not supported, 6 limit or time, 7 output, 130 cancelled.\n"
            + "'powersharp <command> --help' shows the options of a command.\n").ToString();
    }

    /// <summary>The help of a command.</summary>
    public static string Of(CommandSpec command)
    {
        StringBuilder text = new StringBuilder(command.Summary).Append("\n\nUsage: powersharp ").Append(command.Name).Append(' ').Append(command.Usage).Append('\n');
        if (command.Options.Count > 0)
        {
            Append(text, "Options", command.Options);
        }

        Append(text, "Options of every command", GlobalOptions.Specs);
        return text.ToString();
    }

    private static void Append(StringBuilder text, string title, IReadOnlyList<OptionSpec> options)
    {
        _ = text.Append('\n').Append(title).Append(":\n");
        string[] names = [.. options.Select(static option => (option.Short is { } letter ? "-" + letter + ", " : "    ") + "--" + option.Name + (option.Value is null ? string.Empty : " <" + option.Value + ">"))];
        int width = names.Max(static name => name.Length);
        for (int i = 0; i < names.Length; i++)
        {
            _ = text.Append("  ").Append(names[i].PadRight(width + 2)).Append(options[i].Help).Append('\n');
        }
    }
}

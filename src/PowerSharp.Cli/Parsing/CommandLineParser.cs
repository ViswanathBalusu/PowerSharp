// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Cli.Commands;

namespace PowerSharp.Cli.Parsing;

/// <summary>
/// Reads the command line (spec 34 section 6.9, D-086): <c>--name value</c>, <c>--name=value</c>, <c>-o value</c>, <c>-ovalue</c>, several short options without values in one
/// argument, and <c>--</c> before arguments that start with a hyphen. Options can be before and after the arguments, and the global ones before the command too.
/// </summary>
internal static class CommandLineParser
{
    private const string Hint = " 'powersharp --help' lists the commands and options.";

    /// <summary>Reads the arguments.</summary>
    /// <param name="args">The arguments of the program.</param>
    /// <param name="table">The commands.</param>
    /// <exception cref="UsageException">The arguments are not valid.</exception>
    public static ParsedCommandLine Parse(IReadOnlyList<string> args, CommandTable table)
    {
        CommandSpec? command = null;
        var arguments = new List<string>();
        var options = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);
        bool ended = false;
        for (int i = 0; i < args.Count; i++)
        {
            string arg = args[i];
            if (!ended && arg == "--")
            {
                ended = true;
            }
            else if (!ended && arg.StartsWith("--", StringComparison.Ordinal))
            {
                int equals = arg.IndexOf('=', StringComparison.Ordinal);
                string name = equals < 0 ? arg[2..] : arg[2..equals];
                OptionSpec spec = Find(option => option.Name == name) ?? throw Unknown(IsName(name) ? "--" + name : null);
                if (spec.Value is null)
                {
                    Add(spec, equals < 0 ? string.Empty : throw new UsageException("The option --" + spec.Name + " has no value."));
                }
                else
                {
                    Add(spec, equals < 0 ? Next(spec, ref i) : arg[(equals + 1)..]);
                }
            }
            else if (!ended && arg.Length > 1 && arg[0] == '-')
            {
                for (int at = 1; at < arg.Length; at++)
                {
                    char letter = arg[at];
                    OptionSpec spec = Find(option => option.Short == letter) ?? throw Unknown(at == 1 && char.IsAsciiLetter(letter) ? "-" + letter : null);
                    if (spec.Value is null)
                    {
                        Add(spec, string.Empty);
                        continue;
                    }

                    // The rest of the argument is the value, with or without an equals sign.
                    string rest = arg[(at + 1)..];
                    Add(spec, rest.Length == 0 ? Next(spec, ref i) : rest[0] == '=' ? rest[1..] : rest);
                    break;
                }
            }
            else if (command is null && !ended)
            {
                command = table.Find(arg) ?? throw new UsageException("The program has no such command. The commands are " + string.Join(", ", table.Commands.Select(static item => item.Name)) + "." + Hint);
            }
            else
            {
                arguments.Add(arg);
            }
        }

        var parsed = new ParsedCommandLine(command, arguments, options);
        if (parsed.Has("help") || parsed.Has("version"))
        {
            return parsed;
        }

        if (command is null)
        {
            throw new UsageException("The command is missing." + Hint);
        }

        if (arguments.Count < command.MinArguments || arguments.Count > command.MaxArguments)
        {
            throw new UsageException((arguments.Count < command.MinArguments ? "The input is missing." : "There are too many arguments.") + " Usage: powersharp " + command.Name + " " + command.Usage);
        }

        return arguments.Contains(string.Empty) ? throw new UsageException("An argument is empty.") : parsed;

        OptionSpec? Find(Func<OptionSpec, bool> matches)
        {
            return GlobalOptions.Specs.FirstOrDefault(matches) ?? command?.Options.FirstOrDefault(matches);
        }

        void Add(OptionSpec spec, string value)
        {
            if (spec.Value is not null && value.Length == 0)
            {
                throw Missing(spec);
            }

            if (!options.TryGetValue(spec.Name, out IReadOnlyList<string>? values))
            {
                options.Add(spec.Name, new List<string> { value });
            }
            else if (spec.Repeatable)
            {
                ((List<string>)values).Add(value);
            }
            else if (spec.Value is not null)
            {
                throw new UsageException("The option --" + spec.Name + " is there more than once.");
            }
        }

        // A value can be a hyphen alone, for the standard input; anything else that starts with one is the next option.
        string Next(OptionSpec spec, ref int i)
        {
            return i + 1 < args.Count && (args[i + 1] == "-" || !args[i + 1].StartsWith('-')) ? args[++i] : throw Missing(spec);
        }

        UsageException Unknown(string? name)
        {
            string text = name is null ? "An option is not known." : "The option " + name + " is not known.";
            string password = name is "--password" or "-p"
                ? " A password never comes from the command line, where other users can read it: use --password-env or --password-stdin." : string.Empty;
            return new UsageException(text + password + (command is null ? " Options of a command come after its name." : string.Empty) + Hint);
        }
    }

    private static UsageException Missing(OptionSpec spec)
    {
        return new UsageException("The option --" + spec.Name + " needs a value: --" + spec.Name + " <" + spec.Value + ">. A value that starts with a hyphen is written --" + spec.Name + "=<" + spec.Value + ">.");
    }

    // What is not like a name could be anything, a password too, and is not repeated.
    private static bool IsName(string name)
    {
        return name.Length is > 0 and <= 32 && name.All(static c => char.IsAsciiLetterLower(c) || c == '-');
    }
}

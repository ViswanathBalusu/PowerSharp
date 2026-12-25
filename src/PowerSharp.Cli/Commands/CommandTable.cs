// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using PowerSharp.Cli.Output;
using PowerSharp.Cli.Parsing;
using PowerSharp.Security;

namespace PowerSharp.Cli.Commands;

/// <summary>A command of the program.</summary>
/// <param name="Name">The name.</param>
/// <param name="Summary">What it does, in one line.</param>
/// <param name="Usage">Its arguments and main options, for the help.</param>
/// <param name="MinArguments">The least number of arguments that are not options.</param>
/// <param name="MaxArguments">The greatest number of them.</param>
/// <param name="Options">Its options, without the global ones.</param>
/// <param name="Run">Runs it and returns the exit code.</param>
internal sealed record CommandSpec(
    string Name, string Summary, string Usage, int MinArguments, int MaxArguments, IReadOnlyList<OptionSpec> Options, Func<CommandContext, int> Run);

/// <summary>What a command gets.</summary>
/// <param name="Line">The command line.</param>
/// <param name="Options">The global options.</param>
/// <param name="Host">Where the program runs.</param>
/// <param name="Output">Writes results, diagnostics and errors.</param>
/// <param name="Formats">The forms of findings.</param>
/// <param name="Password">The password of the inputs, or <see langword="null"/>.</param>
/// <param name="Token">The token that ends the command.</param>
internal sealed record CommandContext(
    ParsedCommandLine Line, GlobalOptions Options, CliHost Host, ConsoleOutput Output, OutputFormatTable Formats, SecretValue? Password, CancellationToken Token)
{
    /// <summary>Loads an input. Its diagnostics go to the output.</summary>
    /// <exception cref="InputException">The input cannot be read.</exception>
    public Presentation Load(string path)
    {
        Token.ThrowIfCancellationRequested();
        return InputFiles.Read(() => Presentation.Load(path, Options.ToLoadOptions(Password, Output)));
    }
}

/// <summary>The commands of the program (spec 34 section 6.9, AP6). A new command is one more entry; the parser and the help read the table.</summary>
/// <param name="commands">The commands, in the order of the help.</param>
internal sealed class CommandTable(params IReadOnlyList<CommandSpec> commands)
{
    /// <summary>Gets the commands of the program.</summary>
    /// <param name="formats">The forms of findings, which give <c>inspect</c>, <c>validate</c>, <c>lint</c> and <c>scan</c> their options.</param>
    public static CommandTable Create(OutputFormatTable formats)
    {
        return new CommandTable(
            ConvertCommand.Spec,
            InspectCommand.Create(formats),
            RenderCommand.Spec,
            ValidateCommand.Create(formats),
            DescribeCommand.Spec,
            ApplyCommand.Spec,
            LintCommand.Create(formats),
            ScanCommand.Create(formats),
            MergeCommand.Spec,
            CompressCommand.Spec,
            DiffCommand.Spec,
            CodeCommand.Spec);
    }

    /// <summary>Gets the commands.</summary>
    public IReadOnlyList<CommandSpec> Commands { get; } = commands;

    /// <summary>Finds a command.</summary>
    public CommandSpec? Find(string name)
    {
        return Commands.FirstOrDefault(command => command.Name == name);
    }
}

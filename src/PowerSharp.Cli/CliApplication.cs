// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Reflection;
using PowerSharp.Cli.Commands;
using PowerSharp.Cli.Output;
using PowerSharp.Cli.Parsing;
using PowerSharp.Cli.Security;
using PowerSharp.Security;

namespace PowerSharp.Cli;

/// <summary>Runs a command line: reads it, runs the command, and turns every error into a message and an exit code.</summary>
/// <param name="host">Where the program runs.</param>
/// <param name="commands">The commands.</param>
/// <param name="formats">The forms of findings.</param>
internal sealed class CliApplication(CliHost host, CommandTable commands, OutputFormatTable formats)
{
    /// <summary>Makes the program with its own commands.</summary>
    public CliApplication(CliHost host)
        : this(host, CommandTable.Create(OutputFormatTable.Default), OutputFormatTable.Default)
    {
    }

    /// <summary>Gets the version.</summary>
    internal static string Version
    {
        get
        {
            string version = typeof(CliApplication).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "0.0.0";
            int build = version.IndexOf('+', StringComparison.Ordinal);
            return build < 0 ? version : version[..build];
        }
    }

    /// <summary>Runs a command line.</summary>
    /// <param name="args">The arguments.</param>
    /// <param name="cancellation">What ends the command early.</param>
    /// <returns>The exit code.</returns>
    public int Run(IReadOnlyList<string> args, CancellationHandler cancellation)
    {
        var output = new ConsoleOutput(host);
        int exitCode;
        try
        {
            exitCode = Run(args, output, cancellation);
        }
        catch (Exception exception) when (Explain(exception, output.Options, cancellation) is { } failure)
        {
            output.Error(failure);
            exitCode = failure.ExitCode;
        }

        try
        {
            // After a failure too, because that is when they are needed.
            output.SaveDiagnostics();
        }
        catch (Exception exception) when (ErrorMapper.Map(exception) is { } failure)
        {
            output.Error(failure with { ExitCode = ExitCodes.Output });
            exitCode = exitCode == ExitCodes.Success ? ExitCodes.Output : exitCode;
        }

        return exitCode;
    }

    private int Run(IReadOnlyList<string> args, ConsoleOutput output, CancellationHandler cancellation)
    {
        ParsedCommandLine line = CommandLineParser.Parse(args, commands);
        if (line.Has("help"))
        {
            output.Text(line.Command is { } described ? HelpText.Of(described) : HelpText.Of(commands));
            return ExitCodes.Success;
        }

        if (line.Has("version"))
        {
            output.Line("powersharp " + Version);
            return ExitCodes.Success;
        }

        var options = GlobalOptions.From(line);
        if (options.DiagnosticsFile is { } file)
        {
            OutputGuard.Check(file, options.Overwrite);
        }

        output.Options = options;
        using SecretValue? password = PasswordSource.Read(line, host);
        if (options.Timeout is { } timeout)
        {
            cancellation.Start(timeout);
        }

        return line.Command!.Run(new CommandContext(line, options, host, output, formats, password, cancellation.Token));
    }

    private static Failure? Explain(Exception exception, GlobalOptions options, CancellationHandler cancellation)
    {
        Failure? failure = ErrorMapper.Map(exception);
        return failure is { ExitCode: ExitCodes.Cancelled } && cancellation.IsTimeout
            ? new Failure(ExitCodes.Limit, "The command took longer than --timeout allows: " + options.DescribeTimeout() + ".", null)
            : failure;
    }
}

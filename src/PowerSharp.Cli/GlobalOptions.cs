// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using PowerSharp.Cli.Parsing;
using PowerSharp.Conversion.Export;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Fonts;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering.Raster;
using PowerSharp.Security;

namespace PowerSharp.Cli;

/// <summary>The options that every command has (FR-LOW-141), and what they are for the libraries.</summary>
internal sealed record GlobalOptions
{
    private const long Mebibyte = 1 << 20;

    /// <summary>Gets the options as the parser and the help see them.</summary>
    public static IReadOnlyList<OptionSpec> Specs { get; } =
    [
        new("json", "Write the result as JSON to the standard output."),
        new("quiet", "Write only errors and what a command is asked to print.", Short: 'q'),
        new("verbose", "Write every diagnostic, not only warnings and errors.", Short: 'v'),
        new("overwrite", "Replace files that exist. Without it they are never changed."),
        new("font-dir", "Use the fonts of a folder too. Can be repeated.", "dir", Repeatable: true),
        new("no-system-fonts", "Do not use the fonts of the system."),
        new("password-env", "Read the password of the inputs from an environment variable.", "VAR"),
        new("password-stdin", "Read the password of the inputs from the first line of the standard input."),
        new("max-memory", "The most memory for the data of a file, in MiB; 512 by default.", "MiB"),
        new("timeout", "End the command after this time; without it, one file may take 60 seconds.", "s"),
        new("diagnostics", "Write every diagnostic to a file, one JSON object on each line.", "file"),
        new("renderer", "The renderer of images: managed or native.", "name"),
        new("help", "Show the help of the program or of a command.", Short: 'h'),
        new("version", "Show the version."),
    ];

    /// <summary>Gets a value indicating whether the result is JSON.</summary>
    public bool Json { get; init; }

    /// <summary>Gets a value indicating whether only errors are written beside the result.</summary>
    public bool Quiet { get; init; }

    /// <summary>Gets a value indicating whether every diagnostic is written.</summary>
    public bool Verbose { get; init; }

    /// <summary>Gets a value indicating whether files that exist are replaced.</summary>
    public bool Overwrite { get; init; }

    /// <summary>Gets the fonts.</summary>
    public FontOptions Fonts { get; init; } = FontOptions.Default;

    /// <summary>Gets the limits: those for files that nobody vouches for, with what the user changed.</summary>
    public ResourceLimits Limits { get; init; } = ResourceLimits.Untrusted;

    /// <summary>Gets the time that the command has, or <see langword="null"/>.</summary>
    public TimeSpan? Timeout { get; init; }

    /// <summary>Gets the file for the diagnostics, or <see langword="null"/>.</summary>
    public string? DiagnosticsFile { get; init; }

    /// <summary>Gets the renderer of images.</summary>
    public RasterBackendKind Renderer { get; init; }

    /// <summary>Reads the options.</summary>
    /// <exception cref="UsageException">A value is not valid.</exception>
    /// <exception cref="InputException">A folder of fonts does not exist.</exception>
    public static GlobalOptions From(ParsedCommandLine line)
    {
        if (line.Has("quiet") && line.Has("verbose"))
        {
            throw new UsageException("The options --quiet and --verbose exclude each other.");
        }

        IReadOnlyList<string> folders = line.GetAll("font-dir");
        foreach (string folder in folders)
        {
            if (!Directory.Exists(folder))
            {
                throw new CliException(ExitCodes.Input, "A folder of --font-dir does not exist.");
            }
        }

        TimeSpan? timeout = line.GetNumber("timeout", 1, 86_400) is { } seconds ? TimeSpan.FromSeconds(seconds) : null;
        ResourceLimits limits = ResourceLimits.Untrusted;
        if (timeout is not null)
        {
            limits = limits with { MaxDuration = timeout };
        }

        if (line.GetNumber("max-memory", 16, 1 << 20) is { } memory)
        {
            limits = limits with { MemoryBudgetBytes = memory * Mebibyte };
        }

        FontOptions fonts = FontOptions.Default;
        if (folders.Count > 0 || line.Has("no-system-fonts"))
        {
            fonts = fonts with { Sources = fonts.Sources with { Folders = [.. folders], IncludeSystemFonts = !line.Has("no-system-fonts") } };
        }

        return new GlobalOptions
        {
            Json = line.Has("json"),
            Quiet = line.Has("quiet"),
            Verbose = line.Has("verbose"),
            Overwrite = line.Has("overwrite"),
            Fonts = fonts,
            Limits = limits,
            Timeout = timeout,
            DiagnosticsFile = line.Get("diagnostics"),
            Renderer = line.GetChoice("renderer", ("managed", RasterBackendKind.Managed), ("native", RasterBackendKind.Native)) ?? RasterBackendKind.Auto,
        };
    }

    /// <summary>Makes the options to load an input.</summary>
    public LoadOptions ToLoadOptions(SecretValue? password, IDiagnosticsSink sink)
    {
        return new LoadOptions
        {
            Password = password,
            MaxPasswordAttempts = 1,
            Limits = Limits,
            Fonts = Fonts,
            Diagnostics = new DiagnosticsOptions { Sink = sink },
        };
    }

    /// <summary>Makes what every export gets.</summary>
    public ExportExecution ToExecution(IDiagnosticsSink? sink = null, int parallel = 1)
    {
        return new ExportExecution { Fonts = Fonts, Backend = Renderer, Limits = Limits, Diagnostics = sink, MaxDegreeOfParallelism = parallel };
    }

    /// <summary>Gets the time as the user gave it.</summary>
    internal string DescribeTimeout()
    {
        return Timeout is { } time ? ((long)time.TotalSeconds).ToString(CultureInfo.InvariantCulture) + " s" : "no limit";
    }
}

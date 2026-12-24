// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Cli;
using PowerSharp.Cli.Commands;
using PowerSharp.Cli.Output;
using PowerSharp.Cli.Parsing;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Fuzz.Targets;

/// <summary>
/// The command line of the <c>powersharp</c> tool (spec 34 section 6.9, FR-LOW-141): <see cref="CommandLineParser"/> reads the lines of the input as the arguments, with the
/// commands of the program.
/// </summary>
/// <remarks>
/// A run fails when the parser does not either refuse the arguments with a <see cref="UsageException"/> or keep its promises: the arguments fit the command, an option belongs to
/// the command or to all of them, only a repeatable option has several values, and a value is there exactly for an option that has one. The message of a refusal must not have the
/// text that the seeds use for a password (FR-LOW-144).
/// </remarks>
internal sealed class CommandLineTarget : IFuzzTarget
{
    private const string Secret = "S3cret";

    private static readonly CommandTable s_table = CommandTable.Create(OutputFormatTable.Default);

    public string Name => "command-line";

    public FuzzInputFormat InputFormat => FuzzInputFormat.Text;

    public IReadOnlyList<ReadOnlyMemory<byte>> Seeds { get; } = TextInput.Seeds(
        "convert\ndeck.pptx\n-o\ndeck.pdf",
        "--quiet\nconvert\n--to=png\n--slides\n1-3\nin\n--recursive\n-oout",
        "render\n-vqfpng\ndeck.pptx\n--font-dir\na\n--font-dir=b",
        "apply\ndeck.pptx\n--ops\n-\n--dry-run",
        "merge\n--\n--output\n-o\n--\n-",
        "convert\ndeck.pptx\n--password=S3cret",
        "convert\ndeck.pptx\n-pS3cret\n--S3cret\nS3cret",
        "S3cret",
        "--help",
        "lint\n--version\n--rules\n",
        "convert\n--output\n--output=\n-o",
        "");

    public IReadOnlyList<string> Dictionary { get; } =
    [
        "\n", "\n--", "\n-", "--", "-", "=", "\n--\n", "convert", "inspect", "render", "validate", "apply", "lint", "merge", "compress", "--output", "-o", "--json", "--quiet", "-q",
        "--font-dir", "--timeout", "--password-env", "--password-stdin", "--password", "--help", Secret, "\0",
    ];

    public bool CheckDeterminism => true;

    public FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        string[] args = TextInput.Decode(input).Split('\n');
        ParsedCommandLine line;
        try
        {
            line = CommandLineParser.Parse(args, s_table);
        }
        catch (UsageException refusal)
        {
            Require(!refusal.Message.Contains(Secret, StringComparison.Ordinal), "The message repeats what could be a password.");
            return new FuzzRunResult(args.Length, TextInput.Ok + "-refused", refusal.Message);
        }

        var digest = new StringBuilder(line.Command?.Name);
        foreach (string argument in line.Arguments)
        {
            _ = digest.Append('\n').Append(argument);
        }

        foreach ((string name, IReadOnlyList<string> values) in line.Options)
        {
            OptionSpec? option = GlobalOptions.Specs.Concat(line.Command?.Options ?? []).FirstOrDefault(spec => spec.Name == name);
            Require(option is not null, "An option belongs to no command.");
            Require(values.Count == 1 || option!.Repeatable, "An option that cannot be repeated has several values.");
            Require(values.All(value => (value.Length > 0) == (option!.Value is not null)), "A value is missing, or an option without a value has one.");
            _ = digest.Append("\n--").Append(name).Append('=').AppendJoin('|', values);
        }

        if (!line.Has("help") && !line.Has("version"))
        {
            Require(line.Command is { } command && line.Arguments.Count >= command.MinArguments && line.Arguments.Count <= command.MaxArguments, "The arguments do not fit the command.");
            Require(!line.Arguments.Contains(string.Empty), "An argument is empty.");
        }

        return new FuzzRunResult(args.Length, TextInput.Ok + "-" + (line.Command?.Name ?? "none"), digest.ToString());
    }

    private static void Require(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidOperationException(message);
        }
    }
}

// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Text.Json;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Cli.Commands;
using PowerSharp.Cli.Output;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Cli.Tests;

/// <summary>What a command wrote and its exit code.</summary>
internal sealed record CliRun(int ExitCode, string Output, string Error)
{
    /// <summary>Reads the standard output as one JSON document that follows a schema of the folder <c>schemas</c>.</summary>
    public JsonElement Json(string schema)
    {
        using var document = JsonDocument.Parse(Output);
        CliRunner.AssertFollows(document.RootElement, schema);
        return document.RootElement.Clone();
    }
}

/// <summary>Runs command lines in this process, in a folder of its own.</summary>
internal sealed class CliRunner : IDisposable
{
    private readonly TestTempDirectory _folder = new();

    /// <summary>Gets the environment variables.</summary>
    public Dictionary<string, string> Variables { get; } = [];

    /// <summary>Gets or sets the standard input.</summary>
    public byte[] Input { get; set; } = [];

    /// <summary>Gets or sets what is called for every write to the standard error.</summary>
    public Action? OnError { get; set; }

    /// <summary>Gets the commands, or <see langword="null"/> for those of the program.</summary>
    public CommandTable? Commands { get; init; }

    /// <summary>Gets the forms of findings.</summary>
    public OutputFormatTable Formats { get; init; } = OutputFormatTable.Default;

    /// <summary>Gets the path of a file in the folder.</summary>
    public string this[string name] => Path.Combine(_folder.Path, name);

    /// <summary>Gets the names of all files below the folder.</summary>
    public string[] Files => [.. Directory.EnumerateFiles(_folder.Path, "*", SearchOption.AllDirectories)
        .Select(file => Path.GetRelativePath(_folder.Path, file).Replace('\\', '/')).Order(StringComparer.Ordinal)];

    public CliRun Run(params string[] args)
    {
        using var cancellation = new CancellationHandler();
        return Run(cancellation, args);
    }

    public CliRun Run(CancellationHandler cancellation, params string[] args)
    {
        using var input = new MemoryStream(Input);
        using var output = new MemoryStream();
        using var error = new ErrorStream(OnError);
        var host = new CliHost(input, output, error, name => Variables.GetValueOrDefault(name));
        int exitCode = new CliApplication(host, Commands ?? CommandTable.Create(Formats), Formats).Run(args, cancellation);
        return new CliRun(exitCode, Encoding.UTF8.GetString(output.ToArray()), Encoding.UTF8.GetString(error.ToArray()));
    }

    /// <summary>Saves a deck in the folder and returns its path.</summary>
    public string Deck(string name = "deck.pptx", int slides = 2, Action<Presentation>? change = null, string? password = null)
    {
        using Presentation presentation = TestDecks.Create(slides);
        change?.Invoke(presentation);
        string path = this[name];
        _ = Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        if (password is not null)
        {
            presentation.Security.SetPassword(PowerSharp.Security.SecretValue.FromChars(password));
        }

        presentation.Save(path);
        return path;
    }

    public string Write(string name, string text)
    {
        File.WriteAllText(this[name], text);
        return this[name];
    }

    public void Dispose()
    {
        _folder.Dispose();
    }

    /// <summary>Checks the items of a list.</summary>
    internal static void AssertList<T>(IEnumerable<T> actual, params T[] expected)
    {
        T[] items = [.. actual];
        CollectionAssert.AreEqual(expected, items, string.Join(' ', items));
    }

    private sealed class ErrorStream(Action? onWrite) : MemoryStream
    {
        public override void Write(ReadOnlySpan<byte> buffer)
        {
            base.Write(buffer);
            onWrite?.Invoke();
        }
    }

    /// <summary>Checks a JSON document against <c>cli/findings</c>, <c>agent/lint-report</c> and so on.</summary>
    internal static void AssertFollows(JsonElement json, string schema)
    {
        string root = AppContext.BaseDirectory;
        while (!Directory.Exists(Path.Combine(root, "schemas", "cli")))
        {
            root = Path.GetDirectoryName(root) ?? throw new DirectoryNotFoundException("The folder of the schemas is not above the tests.");
        }

        using var document = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(root, "schemas", schema + ".schema.json")));
        JsonSchemaValidationResult result = JsonSchemaValidator.Create(document.RootElement).Validate(json);
        Assert.IsTrue(result.IsValid, schema + ": " + string.Join("; ", result.Violations.Select(static violation => violation.InstancePointer + " " + violation.Message)));
    }
}

/// <summary>Small decks, the same on every run.</summary>
internal static class TestDecks
{
    internal static Presentation Create(int slides)
    {
        var presentation = Presentation.Create(new CreateOptions { IdSeed = new Guid(7, 1, 2, [3, 4, 5, 6, 7, 8, 9, 10]) });
        SlideLayout blank = presentation.Masters[0].Layouts.First(static layout => layout.LayoutType == SlideLayoutType.Blank);
        while (presentation.Slides.Count > 0)
        {
            presentation.Slides.RemoveAt(0);
        }

        for (int i = 1; i <= slides; i++)
        {
            _ = presentation.Slides.Add(blank).Shapes.Shapes.AddTextBox(
                new Rect2D(new Length(1_000_000), new Length(500_000), new Length(4_000_000), new Length(800_000)), FormattableString.Invariant($"Slide text {i}"));
        }

        return presentation;
    }
}

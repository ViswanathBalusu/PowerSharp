#!/usr/bin/env dotnet
// SpecExamplesGen: extracts the examples of the CommonMark specification into the test data of the Markdown parser
// (T40.10.03, used by the conformance tests of T40.10.05; FR-ENH-060, TR-ENH-004).
//
//   dotnet run tools/SpecExamplesGen/SpecExamplesGen.cs -- [--check] [--input <file>] [--root <dir>]
//
// Reads the local copy of the CommonMark Spec 0.31.2 (docs/standards/cache/commonmark-spec-0-31-2.html, fetched by
// tools/fetch-standards and ignored by git) and writes
// tests/PowerSharp.Import.Markdown.Tests/Conformance/SpecExamples/commonmark-0.31.2.json: one object per example with
// its number, the section (the level-2 heading it is under), the Markdown and the expected HTML. The rendered spec
// shows a tab as "→" and marks spaces with <span class="space">; both are turned back into the characters of the
// spec's own test data, and the HTML escapes of the page are decoded.
//
//   --check        write nothing; exit 1 when the committed file differs from a regeneration
//   --input <file> the spec file (default: docs/standards/cache/commonmark-spec-0-31-2.html)
//   --root <dir>   repository root (default: the nearest ancestor of the current directory that holds PowerSharp.slnx)
//
// Exit codes: 0 success, 1 check mismatch, 2 usage or input error. Local files only; no network access.
// The examples are part of the CommonMark Spec (CC BY-SA 4.0); see the LICENSE.md next to the output.
//
// File-based apps publish with NativeAOT by default, which would restore the ILCompiler packages. This repository
// allows no packages beyond the .NET shared framework for tools (spec 02 section 2), so it is off.
#:property PublishAot=false
#:property InvariantGlobalization=true
using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;

return SpecExamplesGenerator.Run(args, Console.Out, Console.Error);

/// <summary>One example of the specification.</summary>
internal sealed record SpecExample(int Number, string Section, string Markdown, string Html);

/// <summary>Extracts the examples and writes the JSON file.</summary>
internal static partial class SpecExamplesGenerator
{
    private const string OutputPath = "tests/PowerSharp.Import.Markdown.Tests/Conformance/SpecExamples/commonmark-0.31.2.json";
    private const string DefaultInput = "docs/standards/cache/commonmark-spec-0-31-2.html";
    private const int ExpectedCount = 652;

    public static int Run(string[] args, TextWriter output, TextWriter error)
    {
        bool check = false;
        string? input = null;
        string? root = null;
        for (int i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--check":
                    check = true;
                    break;
                case "--input" when i + 1 < args.Length:
                    input = args[++i];
                    break;
                case "--root" when i + 1 < args.Length:
                    root = args[++i];
                    break;
                default:
                    error.WriteLine($"Unknown or incomplete argument: {args[i]}");
                    return 2;
            }
        }

        root ??= FindRoot(Directory.GetCurrentDirectory());
        if (root is null)
        {
            error.WriteLine("Cannot find the repository root (a directory that holds PowerSharp.slnx); pass --root.");
            return 2;
        }

        input ??= Path.Combine(root, DefaultInput);
        if (!File.Exists(input))
        {
            error.WriteLine($"The CommonMark spec is not cached at {input}. Run tools/fetch-standards first (it needs the owner's approval to use the network).");
            return 2;
        }

        List<SpecExample> examples;
        try
        {
            examples = Extract(File.ReadAllText(input, Encoding.UTF8));
        }
        catch (InvalidDataException ex)
        {
            error.WriteLine(ex.Message);
            return 2;
        }

        string json = Serialize(examples);
        string target = Path.Combine(root, OutputPath);
        if (check)
        {
            string current = File.Exists(target) ? File.ReadAllText(target, Encoding.UTF8) : string.Empty;
            if (!string.Equals(current.ReplaceLineEndings("\n"), json, StringComparison.Ordinal))
            {
                error.WriteLine($"{OutputPath} differs from a regeneration; run the tool without --check.");
                return 1;
            }

            output.WriteLine($"{OutputPath} is up to date ({examples.Count} examples).");
            return 0;
        }

        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        File.WriteAllText(target, json, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        output.WriteLine($"Wrote {OutputPath}: {examples.Count} examples.");
        return 0;
    }

    public static List<SpecExample> Extract(string html)
    {
        List<(int Position, string Title)> sections = [];
        foreach (Match heading in HeadingPattern().Matches(html))
        {
            sections.Add((heading.Index, heading.Groups["title"].Value.Trim()));
        }

        List<SpecExample> examples = [];
        foreach (Match example in ExamplePattern().Matches(html))
        {
            int number = int.Parse(example.Groups["number"].Value, CultureInfo.InvariantCulture);
            if (number != examples.Count + 1)
            {
                throw new InvalidDataException($"Example {number} is out of order.");
            }

            string section = sections.LastOrDefault(s => s.Position < example.Index).Title
                ?? throw new InvalidDataException($"Example {number} has no section.");
            examples.Add(new SpecExample(number, DecodeHtml(section), Decode(example.Groups["markdown"].Value, number), Decode(example.Groups["html"].Value, number)));
        }

        if (examples.Count != ExpectedCount)
        {
            throw new InvalidDataException($"Read {examples.Count} examples; CommonMark 0.31.2 has {ExpectedCount}.");
        }

        return examples;
    }

    private static string Decode(string code, int number)
    {
        string text = code.Replace("<span class=\"space\"> </span>", " ", StringComparison.Ordinal).Replace('→', '\t');
        if (text.Contains('<', StringComparison.Ordinal))
        {
            throw new InvalidDataException($"Example {number} has markup that the extractor does not know.");
        }

        return DecodeHtml(text);
    }

    private static string DecodeHtml(string text)
    {
        return text
            .Replace("&lt;", "<", StringComparison.Ordinal)
            .Replace("&gt;", ">", StringComparison.Ordinal)
            .Replace("&quot;", "\"", StringComparison.Ordinal)
            .Replace("&amp;", "&", StringComparison.Ordinal);
    }

    private static string Serialize(List<SpecExample> examples)
    {
        using MemoryStream stream = new();
        using (Utf8JsonWriter writer = new(stream, new JsonWriterOptions { Indented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping, NewLine = "\n" }))
        {
            writer.WriteStartArray();
            foreach (SpecExample example in examples)
            {
                writer.WriteStartObject();
                writer.WriteNumber("example", example.Number);
                writer.WriteString("section", example.Section);
                writer.WriteString("markdown", example.Markdown);
                writer.WriteString("html", example.Html);
                writer.WriteEndObject();
            }

            writer.WriteEndArray();
        }

        return Encoding.UTF8.GetString(stream.ToArray()) + "\n";
    }

    private static string? FindRoot(string? directory)
    {
        for (; directory is not null; directory = Path.GetDirectoryName(directory))
        {
            if (File.Exists(Path.Combine(directory, "PowerSharp.slnx")))
            {
                return directory;
            }
        }

        return null;
    }

    [GeneratedRegex("""<h[12] id="[^"]*" class="definition">\s*<span class="number">[^<]*</span>(?<title>[^<]*)</h[12]>""", RegexOptions.CultureInvariant)]
    private static partial Regex HeadingPattern();

    [GeneratedRegex("""<div class="example" id="example-(?<number>\d+)">.*?<code class="language-markdown">(?<markdown>.*?)</code></pre>.*?<code class="language-html">(?<html>.*?)</code></pre>""", RegexOptions.CultureInvariant | RegexOptions.Singleline)]
    private static partial Regex ExamplePattern();
}

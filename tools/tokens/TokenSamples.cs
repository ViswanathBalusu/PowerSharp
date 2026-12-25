// Copyright (c) PowerSharp contributors. Licensed under the MIT license.
// The sample generator of the token corpus (T36.08.01). This file is compiled into tools/tokens/GenerateSamples.cs with #:include and into tests/PowerSharp.Tests.

using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Tools.Tokens;

/// <summary>One sample: its text and what the sidecar says about it.</summary>
/// <param name="Id">The identifier, unique in its file.</param>
/// <param name="Text">The text, without a line that is only the separator.</param>
internal sealed record TokenSample(string Id, string Text);

/// <summary>A text file of samples and its sidecar.</summary>
/// <param name="Path">The path below <c>corpus/tokens</c>, without an extension.</param>
/// <param name="Kind"><c>deck</c>, <c>text</c> or <c>code</c>.</param>
/// <param name="Language">The BCP 47 tag of the language.</param>
/// <param name="Script">The ISO 15924 code of the script.</param>
/// <param name="Source">Where the text is from: a corpus identifier or <c>team</c>.</param>
/// <param name="License">The SPDX license.</param>
/// <param name="Samples">The samples.</param>
internal sealed record TokenSampleFile(string Path, string Kind, string Language, string Script, string Source, string License, IReadOnlyList<TokenSample> Samples);

/// <summary>
/// Makes the samples of the token corpus (FR-TST-390, SR-TST-008): the <see cref="DeckView"/> JSON and prompt text of single slides of the redistributable corpus decks at each
/// detail level, the same of a small deck built from the texts of each language, and the texts themselves.
/// </summary>
/// <remarks>
/// A file per sample would make thousands of small ones, so a text file holds the samples of one deck or language with a line <c>%%</c> between them, and the JSON file beside it is
/// the sidecar of all of them. The counts are added by <c>CountTokens</c>.
/// </remarks>
internal static class TokenSamples
{
    /// <summary>The line between two samples.</summary>
    internal const string Separator = "%%";

    /// <summary>The most slides that are taken from a deck, evenly spread over it.</summary>
    internal const int SlidesPerDeck = 7;

    // The directories whose files are all generated.
    private static readonly string[] s_generated = ["decks", "language-decks"];

    private const string Joint = "\n" + Separator + "\n";

    /// <summary>Makes all sample files.</summary>
    /// <param name="root">The repository root; the decks have to be in its <c>corpus/.cache</c>.</param>
    /// <returns>The files, ordered by path.</returns>
    /// <exception cref="FileNotFoundException">A deck is not in the cache.</exception>
    internal static IReadOnlyList<TokenSampleFile> Create(string root)
    {
        List<TokenSampleFile> files = [.. CreateTexts(root)];
        files.AddRange([.. files.Where(static file => file.Kind == "text").Select(CreateLanguageDeck)]);
        JsonNode manifest = JsonNode.Parse(File.ReadAllText(Path.Combine(root, "corpus", "manifest", "team-authored.json")))!;
        foreach (JsonNode? entry in manifest["entries"]!.AsArray())
        {
            // Text of a file that may not be passed on must not get into the repository (FR-TST-483).
            if ((bool)entry!["redistributable"]! && (string)entry["format"]! == "pptx" && (string)entry["status"]! == "active")
            {
                string sha256 = (string)entry["sha256"]!;
                string id = (string)entry["id"]!;
                using FileStream stream = File.OpenRead(Path.Combine(root, "corpus", ".cache", sha256[..2], sha256));
                using var presentation = Presentation.Load(stream);
                files.Add(new TokenSampleFile("decks/" + id[(id.IndexOf('/', StringComparison.Ordinal) + 1)..], "deck", "en", "Latn", id, (string)entry["license"]!, Describe(presentation)));
            }
        }

        return [.. files.OrderBy(static file => file.Path, StringComparer.Ordinal)];
    }

    /// <summary>Reads the committed texts of <c>corpus/tokens/texts</c>.</summary>
    internal static IEnumerable<TokenSampleFile> CreateTexts(string root)
    {
        string directory = Path.Combine(root, "corpus", "tokens", "texts");
        JsonNode index = JsonNode.Parse(File.ReadAllText(Path.Combine(directory, "index.json")))!;
        foreach (JsonNode? file in index["files"]!.AsArray())
        {
            string name = (string)file!["name"]!;
            yield return new TokenSampleFile(
                "texts/" + name, (string)file["kind"]!, (string)file["language"]!, (string)file["script"]!, (string)index["source"]!, (string)index["license"]!, Read(File.ReadAllText(Path.Combine(directory, name + ".txt"))));
        }
    }

    /// <summary>Builds a deck of the texts of a language, one slide for each, and describes it.</summary>
    internal static TokenSampleFile CreateLanguageDeck(TokenSampleFile texts)
    {
        // The seed fixes the identifiers and so the entity tag in the view.
        using var presentation = Presentation.Create(new CreateOptions { IdSeed = new Guid(SHA256.HashData(Encoding.UTF8.GetBytes(texts.Path)).AsSpan(0, 16)) });
        foreach (TokenSample text in texts.Samples)
        {
            Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[6]);
            string[] sentences = text.Text.Split(["。", "। ", ". ", "? ", "؟ ", "۔ "], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            _ = slide.Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, Box(0.5, 0.4, 12, 1), sentences[0]);
            _ = slide.Shapes.Shapes.AddAutoShape(PresetShape.RoundRectangle, Box(0.5, 1.8, 12, 5), text.Text);
        }

        return texts with { Path = texts.Path.Replace("texts/", "language-decks/", StringComparison.Ordinal), Kind = "deck", Samples = Describe(presentation) };
    }

    /// <summary>Describes single slides of a deck at every detail level, as JSON and as prompt text.</summary>
    internal static IReadOnlyList<TokenSample> Describe(Presentation presentation)
    {
        List<TokenSample> samples = [];
        int count = presentation.Slides.Count;
        int taken = Math.Min(count, SlidesPerDeck);
        for (int i = 0; i < taken; i++)
        {
            Slide slide = presentation.Slides[i * count / taken];
            foreach (DetailLevel detail in Enum.GetValues<DetailLevel>())
            {
                DeckView view = presentation.Describe(new DescribeOptions(detail, [ElementRef.Of(slide)]));
                string id = string.Create(CultureInfo.InvariantCulture, $"{ElementRef.Of(slide)}/{detail.ToString().ToLowerInvariant()}/");
                samples.Add(new TokenSample(id + "json", view.ToJson()));
                samples.Add(new TokenSample(id + "prompt", view.ToPromptText().TrimEnd('\n')));
            }
        }

        return samples;
    }

    /// <summary>Joins samples to the text of a file.</summary>
    /// <exception cref="InvalidOperationException">A sample has a separator line or a carriage return.</exception>
    internal static string Write(IReadOnlyList<TokenSample> samples)
    {
        foreach (TokenSample sample in samples)
        {
            if (("\n" + sample.Text + "\n").Contains(Joint, StringComparison.Ordinal) || sample.Text.Contains('\r', StringComparison.Ordinal))
            {
                throw new InvalidOperationException($"The sample {sample.Id} has a line '{Separator}' or a carriage return.");
            }
        }

        return string.Join(Joint, samples.Select(static sample => sample.Text)) + "\n";
    }

    /// <summary>Splits the text of a file into samples with numbers for names.</summary>
    internal static IReadOnlyList<TokenSample> Read(string text)
    {
        string content = text.ReplaceLineEndings("\n");
        return [.. (content.EndsWith('\n') ? content[..^1] : content).Split(Joint).Select(static (part, i) => new TokenSample((i + 1).ToString(CultureInfo.InvariantCulture), part))];
    }

    /// <summary>Writes the sidecar of a file, without counts.</summary>
    internal static JsonObject Sidecar(TokenSampleFile file)
    {
        return new JsonObject
        {
            ["kind"] = file.Kind,
            ["language"] = file.Language,
            ["script"] = file.Script,
            ["source"] = file.Source,
            ["license"] = file.License,
            ["textSha256"] = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(Write(file.Samples)))),
            ["tokenizers"] = new JsonArray(),
            ["samples"] = new JsonArray([.. file.Samples.Select(static sample => (JsonNode)sample.Id)]),
            ["counts"] = new JsonObject(),
        };
    }

    /// <summary>Runs the command line of <c>GenerateSamples</c>.</summary>
    internal static int Run(string[] args, TextWriter output, TextWriter error)
    {
        bool check = args.Contains("--check");
        string? root = null;
        for (int i = 0; i < args.Length; i++)
        {
            if (args[i] == "--root" && i + 1 < args.Length)
            {
                root = args[++i];
            }
            else if (args[i] != "--check")
            {
                error.WriteLine("Usage: dotnet run tools/tokens/GenerateSamples.cs -- [--check] [--root <dir>]");
                return 2;
            }
        }

        for (DirectoryInfo? directory = new(Directory.GetCurrentDirectory()); root is null && directory is not null; directory = directory.Parent)
        {
            root = File.Exists(Path.Combine(directory.FullName, "PowerSharp.slnx")) ? directory.FullName : null;
        }

        if (root is null)
        {
            error.WriteLine("PowerSharp.slnx was not found; name the repository with --root.");
            return 2;
        }

        IReadOnlyList<TokenSampleFile> files = Create(root);
        string target = Path.Combine(root, "corpus", "tokens");
        HashSet<string> written = new(StringComparer.Ordinal);
        int changed = 0;
        foreach (TokenSampleFile file in files)
        {
            JsonObject sidecar = Sidecar(file);
            string path = Path.Combine(target, file.Path);
            _ = written.Add(Path.GetFullPath(path + ".txt"));

            // The counts stay when the text is the same; otherwise CountTokens has to run again.
            if (File.Exists(path + ".json") && JsonNode.Parse(File.ReadAllText(path + ".json")) is JsonObject old && (string?)old["textSha256"] == (string?)sidecar["textSha256"])
            {
                sidecar["tokenizers"] = old["tokenizers"]!.DeepClone();
                sidecar["counts"] = old["counts"]!.DeepClone();
            }

            changed += Update(path + ".txt", Write(file.Samples), check, output) + Update(path + ".json", TokenCounts.ToText(sidecar), check, output);
        }

        foreach (string stale in s_generated.Select(name => Path.Combine(target, name)).Where(Directory.Exists).SelectMany(static directory => Directory.GetFiles(directory, "*.txt"))
            .Where(path => !written.Contains(Path.GetFullPath(path))).Order(StringComparer.Ordinal))
        {
            changed++;
            output.WriteLine("stale: " + Path.GetRelativePath(target, stale));
            if (!check)
            {
                File.Delete(stale);
                File.Delete(Path.ChangeExtension(stale, ".json"));
            }
        }

        output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{files.Sum(static file => file.Samples.Count)} samples in {files.Count} files, {changed} files {(check ? "differ" : "changed")}."));
        return check && changed > 0 ? 1 : 0;
    }

    private static int Update(string path, string text, bool check, TextWriter output)
    {
        if (File.Exists(path) && File.ReadAllText(path).ReplaceLineEndings("\n") == text)
        {
            return 0;
        }

        if (check)
        {
            output.WriteLine("differs: " + path);
        }
        else
        {
            _ = Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, text);
        }

        return 1;
    }

    private static Rect2D Box(double x, double y, double width, double height)
    {
        return new Rect2D(Length.FromInches(x), Length.FromInches(y), Length.FromInches(width), Length.FromInches(height));
    }
}

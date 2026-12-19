// Copyright (c) PowerSharp contributors. Licensed under the MIT license.
// The manifest that the generators of tools/corpus-decks share. This file is compiled into the file-based apps with #:include and into
// tests/PowerSharp.Tests.

using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace PowerSharp.CorpusDecks;

/// <summary>
/// The manifest of the generated decks of spec 10 (FR-TST-040, FR-TST-075). It holds one entry per deck; a generator replaces its own entry and
/// keeps those of the others.
/// </summary>
internal static class DeckManifest
{
    /// <summary>The path of the manifest below the repository root.</summary>
    public const string ManifestPath = "corpus/visual/formatting/manifest.json";

    private static readonly JsonWriterOptions s_options = new() { Indented = true, NewLine = "\n", Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>Replaces or adds the entry of a deck; the entries are sorted by name.</summary>
    /// <param name="manifest">The current text of the manifest, or an empty string.</param>
    /// <param name="name">The file name of the deck.</param>
    /// <param name="generator">The path of the generator below the repository root.</param>
    /// <param name="deck">The bytes of the deck.</param>
    /// <param name="purpose">What the deck is for.</param>
    /// <returns>The JSON text, with LF line ends.</returns>
    public static string Update(string manifest, string name, string generator, byte[] deck, string purpose)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        ArgumentNullException.ThrowIfNull(deck);
        SortedDictionary<string, JsonNode> files = new(StringComparer.Ordinal);
        if (manifest.Length > 0)
        {
            foreach (JsonNode? file in JsonNode.Parse(manifest)!["files"]!.AsArray())
            {
                files.Add((string)file!["name"]!, file.DeepClone());
            }
        }

        files[name] = new JsonObject
        {
            ["name"] = name,
            ["generator"] = generator,
            ["format"] = "pptx",
            ["size"] = deck.Length,
            ["sha256"] = Convert.ToHexStringLower(SHA256.HashData(deck)),
            ["author"] = "PowerSharp team",
            ["license"] = "MIT",
            ["purpose"] = purpose,
            ["renderedWith"] = "PowerPoint 16.0 build 20625, 32-bit, Office Home & Business 2019",
        };
        JsonObject root = new()
        {
            ["schema"] = 1,
            ["description"] = "Decks of spec 10 that are made by their generators and not committed (FR-TST-040). Regenerate with: dotnet run <generator> -- --out <dir>.",
            ["files"] = new JsonArray([.. files.Values]),
        };

        using MemoryStream stream = new();
        using (Utf8JsonWriter writer = new(stream, s_options))
        {
            root.WriteTo(writer);
        }

        return Encoding.UTF8.GetString(stream.ToArray()) + "\n";
    }

    /// <summary>The command line of a generator.</summary>
    /// <param name="args">The arguments: <c>--check</c>, <c>--root &lt;dir&gt;</c>, <c>--out &lt;dir&gt;</c>.</param>
    /// <param name="output">The standard output.</param>
    /// <param name="error">The standard error.</param>
    /// <param name="fileName">The file name of the deck.</param>
    /// <param name="deck">The bytes of the deck.</param>
    /// <param name="update">Updates the entry of the deck in the text of the manifest.</param>
    /// <returns>0 on success, 1 when <c>--check</c> finds a difference, 2 for a usage error.</returns>
    public static int Run(string[] args, TextWriter output, TextWriter error, string fileName, byte[] deck, Func<string, byte[], string> update)
    {
        bool check = false;
        string? root = null;
        string? outDirectory = null;
        for (int i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--check":
                    check = true;
                    break;
                case "--root" when i + 1 < args.Length:
                    root = args[++i];
                    break;
                case "--out" when i + 1 < args.Length:
                    outDirectory = args[++i];
                    break;
                default:
                    error.WriteLine("Usage: [--check] [--root <dir>] [--out <dir>]");
                    return 2;
            }
        }

        for (DirectoryInfo? directory = new(Directory.GetCurrentDirectory()); root is null && directory is not null; directory = directory.Parent)
        {
            root = File.Exists(Path.Combine(directory.FullName, "PowerSharp.slnx")) ? directory.FullName : null;
        }

        if (root is null)
        {
            error.WriteLine("The repository root (PowerSharp.slnx) was not found; pass --root.");
            return 2;
        }

        if (outDirectory is not null)
        {
            Directory.CreateDirectory(outDirectory);
            File.WriteAllBytes(Path.Combine(outDirectory, fileName), deck);
            output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"Wrote {fileName} ({deck.Length} bytes) to {outDirectory}"));
        }

        string manifestFile = Path.Combine(root, ManifestPath);
        string current = File.Exists(manifestFile) ? File.ReadAllText(manifestFile).Replace("\r\n", "\n", StringComparison.Ordinal) : string.Empty;
        string manifest = update(current, deck);
        if (string.Equals(current, manifest, StringComparison.Ordinal))
        {
            output.WriteLine(manifestFile + " is up to date.");
            return 0;
        }

        if (check)
        {
            error.WriteLine(manifestFile + " differs from a regeneration; run the generator without --check and commit the result.");
            return 1;
        }

        Directory.CreateDirectory(Path.GetDirectoryName(manifestFile)!);
        File.WriteAllText(manifestFile, manifest, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        output.WriteLine("Wrote " + manifestFile);
        return 0;
    }
}

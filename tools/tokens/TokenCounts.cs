// Copyright (c) PowerSharp contributors. Licensed under the MIT license.
// The reference counts of the token corpus (T36.08.02). This file is compiled into tools/tokens/CountTokens.cs with #:include and into tests/PowerSharp.Tests.

using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace PowerSharp.Tools.Tokens;

/// <summary>A reference tokenizer: its vocabulary file with the hash that its publisher gives.</summary>
/// <param name="Name">The name.</param>
/// <param name="Url">Where the vocabulary is published.</param>
/// <param name="Sha256">The SHA-256 of the file, which is its version.</param>
internal sealed record TokenVocabulary(string Name, string Url, string Sha256)
{
    /// <summary>Gets the path of the file in the standards cache.</summary>
    internal string CachePath => "suites/token-vocabularies/" + Name + ".tiktoken";
}

/// <summary>
/// Counts the tokens of the samples of <c>corpus/tokens</c> with the reference tokenizers, outside of the library (FR-TST-391, FR-TST-393), and writes the counts into the
/// sidecars with the names of the tokenizers and the hashes of their vocabularies.
/// </summary>
/// <remarks>The vocabularies stay out of the repository, in the cache of the external suites (<c>token-vocabularies</c> of <c>tests/external-suites.json</c>).</remarks>
internal static class TokenCounts
{
    private const string Suite = "token-vocabularies";
    private static readonly JsonWriterOptions s_json = new() { Indented = true, NewLine = "\n", Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>Reads the vocabularies that the registry has with a hash.</summary>
    internal static IReadOnlyList<TokenVocabulary> ReadRegistry(string root)
    {
        JsonNode registry = JsonNode.Parse(File.ReadAllText(Path.Combine(root, "tests", "external-suites.json")))!;
        JsonNode suite = registry["suites"]!.AsArray().Single(static suite => (string)suite!["name"]! == Suite)!;
        return
        [
            .. suite["archives"]!.AsArray().Where(static archive => archive!["sha256"] is not null)
                .Select(static archive => new TokenVocabulary(Path.GetFileNameWithoutExtension((string)archive!["cachePath"]!), (string)archive["url"]!, (string)archive["sha256"]!)),
        ];
    }

    /// <summary>Reads a vocabulary from the cache and checks its hash.</summary>
    /// <exception cref="FileNotFoundException">The file is not in the cache.</exception>
    /// <exception cref="InvalidDataException">The file is another one.</exception>
    internal static BytePairTokenizer Load(string cache, TokenVocabulary vocabulary)
    {
        string path = Path.Combine(cache, vocabulary.CachePath);
        if (!File.Exists(path))
        {
            throw new FileNotFoundException($"{path} is missing; fetch it with: dotnet run tools/suites/FetchSuites.cs -- --only {Suite}", path);
        }

        byte[] content = File.ReadAllBytes(path);
        string hash = Convert.ToHexStringLower(SHA256.HashData(content));
        return hash == vocabulary.Sha256
            ? BytePairTokenizer.Read(vocabulary.Name, new StringReader(Encoding.ASCII.GetString(content)))
            : throw new InvalidDataException($"{path} has the SHA-256 {hash}, not {vocabulary.Sha256}.");
    }

    /// <summary>Writes the counts of the samples of a text file into its sidecar.</summary>
    /// <param name="text">The text of the sample file.</param>
    /// <param name="sidecar">The sidecar, which is changed.</param>
    /// <param name="tokenizers">The tokenizers with the versions of their vocabularies.</param>
    /// <exception cref="InvalidDataException">The text is not the one the sidecar was written for.</exception>
    internal static void Count(string text, JsonObject sidecar, IReadOnlyList<(BytePairTokenizer Tokenizer, string Version)> tokenizers)
    {
        string content = text.ReplaceLineEndings("\n");
        if (Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(content))) != (string?)sidecar["textSha256"])
        {
            throw new InvalidDataException("The text does not have the hash of its sidecar; run tools/tokens/GenerateSamples.cs first.");
        }

        string[] samples = content[..^1].Split("\n%%\n");
        if (samples.Length != sidecar["samples"]!.AsArray().Count)
        {
            throw new InvalidDataException("The text and the sidecar do not have the same number of samples.");
        }

        sidecar["tokenizers"] = new JsonArray([.. tokenizers.Select(static entry => (JsonNode)new JsonObject { ["name"] = entry.Tokenizer.Name, ["version"] = "sha256:" + entry.Version })]);
        var counts = new JsonObject();
        foreach ((BytePairTokenizer tokenizer, _) in tokenizers)
        {
            counts[tokenizer.Name] = new JsonArray([.. samples.Select(sample => (JsonNode)tokenizer.Count(sample))]);
        }

        sidecar["counts"] = counts;
    }

    /// <summary>Writes the manifest: what the corpus has and what it was counted with.</summary>
    internal static JsonObject Manifest(IReadOnlyDictionary<string, JsonObject> sidecars, IReadOnlyList<TokenVocabulary> vocabularies)
    {
        return new JsonObject
        {
            ["$comment"] = "The token corpus (FR-TST-390 to FR-TST-393). Generated by tools/tokens/GenerateSamples.cs and tools/tokens/CountTokens.cs; spec 36 (SR-TST-008) describes the format.",
            ["samples"] = sidecars.Values.Sum(static sidecar => sidecar["samples"]!.AsArray().Count),
            ["languages"] = new JsonArray([.. sidecars.Values.Select(static sidecar => (string)sidecar["language"]!).Distinct(StringComparer.Ordinal).Where(static language => language != "zxx").Order(StringComparer.Ordinal).Select(static language => (JsonNode)language)]),
            ["tokenizers"] = new JsonArray([.. vocabularies.Select(static vocabulary => (JsonNode)new JsonObject { ["name"] = vocabulary.Name, ["url"] = vocabulary.Url, ["sha256"] = vocabulary.Sha256, ["license"] = "MIT" })]),
            ["files"] = new JsonArray([.. sidecars.Select(static file => (JsonNode)new JsonObject { ["path"] = file.Key, ["samples"] = file.Value["samples"]!.AsArray().Count, ["sha256"] = (string)file.Value["textSha256"]! })]),
        };
    }

    /// <summary>Runs the command line of <c>CountTokens</c>.</summary>
    internal static int Run(string[] args, TextWriter output, TextWriter error)
    {
        bool check = args.Contains("--check");
        string? root = null;
        string? cache = null;
        for (int i = 0; i < args.Length; i++)
        {
            if (args[i] is "--root" or "--cache" && i + 1 < args.Length)
            {
                _ = args[i] == "--root" ? root = args[i + 1] : cache = args[i + 1];
                i++;
            }
            else if (args[i] != "--check")
            {
                error.WriteLine("Usage: dotnet run tools/tokens/CountTokens.cs -- [--check] [--root <dir>] [--cache <dir>]");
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

        cache ??= Path.Combine(root, "docs", "standards", "cache");
        IReadOnlyList<TokenVocabulary> vocabularies = ReadRegistry(root);
        List<(BytePairTokenizer, string)> tokenizers = [];
        try
        {
            tokenizers.AddRange(vocabularies.Select(vocabulary => (Load(cache, vocabulary), vocabulary.Sha256)));
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException)
        {
            error.WriteLine(exception.Message);
            return 1;
        }

        string corpus = Path.Combine(root, "corpus", "tokens");
        SortedDictionary<string, JsonObject> sidecars = new(StringComparer.Ordinal);
        int changed = 0;
        foreach (string path in Directory.EnumerateFiles(corpus, "*.txt", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
        {
            string name = Path.GetRelativePath(corpus, path).Replace('\\', '/');
            var sidecar = (JsonObject)JsonNode.Parse(File.ReadAllText(Path.ChangeExtension(path, ".json")))!;
            try
            {
                Count(File.ReadAllText(path), sidecar, tokenizers);
            }
            catch (InvalidDataException exception)
            {
                error.WriteLine(name + ": " + exception.Message);
                return 1;
            }

            sidecars.Add(name, sidecar);
            changed += Update(Path.ChangeExtension(path, ".json"), sidecar);
        }

        changed += Update(Path.Combine(corpus, "manifest.json"), Manifest(sidecars, vocabularies));
        output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{sidecars.Values.Sum(static sidecar => sidecar["samples"]!.AsArray().Count)} samples counted with {string.Join(", ", vocabularies.Select(static vocabulary => vocabulary.Name))}; {changed} files {(check ? "differ" : "changed")}."));
        return check && changed > 0 ? 1 : 0;

        int Update(string path, JsonNode node)
        {
            string text = ToText(node);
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
                File.WriteAllText(path, text);
            }

            return 1;
        }
    }

    /// <summary>Writes JSON with the lists of numbers and names on one line each, so that a sidecar stays short.</summary>
    internal static string ToText(JsonNode node)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, s_json))
        {
            Write(writer, node);
        }

        return Encoding.UTF8.GetString(stream.ToArray()) + "\n";
    }

    private static void Write(Utf8JsonWriter writer, JsonNode? node)
    {
        if (node is JsonObject properties)
        {
            writer.WriteStartObject();
            foreach ((string name, JsonNode? value) in properties)
            {
                writer.WritePropertyName(name);
                Write(writer, value);
            }

            writer.WriteEndObject();
        }
        else if (node is JsonArray { Count: > 0 } list && list.All(static item => item is JsonValue))
        {
            writer.WriteRawValue("[" + string.Join(", ", list.Select(static item => item!.ToJsonString(new JsonSerializerOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))) + "]");
        }
        else if (node is JsonArray items)
        {
            writer.WriteStartArray();
            foreach (JsonNode? item in items)
            {
                Write(writer, item);
            }

            writer.WriteEndArray();
        }
        else if (node is null)
        {
            writer.WriteNullValue();
        }
        else
        {
            node.WriteTo(writer);
        }
    }
}

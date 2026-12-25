// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Xml.Linq;
using PowerSharp.Conformance.Pptx;
using PowerSharp.Conformance.RoundTrip;
using PowerSharp.Formats.Pptx;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing.Conformance;
using PowerSharp.Testing.Corpus;
using PowerSharp.Testing.Snapshots;

namespace PowerSharp.Conformance.Corpora;

/// <summary>A file of a feature corpus.</summary>
/// <param name="Id">The ID in the manifests of the corpus, or <c>generated/</c> and the name of a deck that the tests build.</param>
/// <param name="Sha256">The hash of a file of the corpus; <see langword="null"/> for a deck that the tests build.</param>
/// <param name="Repairs">The codes of the repairs that loading makes, for a damaged file.</param>
internal sealed record FeatureFile(string Id, string? Sha256, IReadOnlyList<string> Repairs)
{
    public bool IsGenerated => Id.StartsWith(FeatureCorpus.GeneratedPrefix, StringComparison.Ordinal);
}

/// <summary>
/// The files that cover one area of the format, from <c>corpus/&lt;area&gt;/manifest.json</c>. The manifest lists the cases that the area has, and for each of them the files that hold it. A case is a token
/// of <see cref="MarkupTokens"/> or a name that the area gives to something that takes more than one element to see. The files are decks of the corpus store, and decks that the tests build because no
/// file of the store holds a case.
/// </summary>
internal sealed class FeatureCorpus
{
    public const string GeneratedPrefix = "generated/";

    private const int MaxFilesPerCase = 2;

    private static readonly string[] s_formats = ["pptx", "pptm", "potx", "potm", "ppsx", "ppsm"];

    // Repairs that a reader makes without an entry in the load report: a duplicate ID and a picture without a fill.
    private static readonly string[] s_repairsOfReaders = ["PS0902", "PS1423"];

    private static readonly JsonSerializerOptions s_json = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private static readonly Lock s_update = new();

    private readonly Dictionary<string, (string[] Repairs, Func<byte[]> Build)> _generated = new(StringComparer.Ordinal);

    /// <summary>Gets the folder below <c>corpus/</c>.</summary>
    public required string Area { get; init; }

    /// <summary>Gets the source file of the decks that the tests build.</summary>
    public required string Generator { get; init; }

    /// <summary>Gets the cases that the schemas do not list.</summary>
    public required IReadOnlyCollection<string> Cases { get; init; }

    /// <summary>Gets what lists the cases of the schemas; the test is inconclusive without them.</summary>
    public Func<IEnumerable<string>>? SchemaCases { get; init; }

    /// <summary>Gets what finds the cases that are no tokens, in one part.</summary>
    public Action<string, XElement, HashSet<string>>? Scan { get; init; }

    /// <summary>Gets what finds the cases of a whole package that are not in its markup.</summary>
    public Action<byte[], HashSet<string>>? ScanPackage { get; init; }

    public string ManifestPath => Path.Combine(Corpus.Default.RepositoryRoot, "corpus", Area, "manifest.json");

    /// <summary>Adds a deck that the tests build.</summary>
    /// <param name="name">The name behind <see cref="GeneratedPrefix"/>.</param>
    /// <param name="build">Builds it, the same bytes each time.</param>
    /// <param name="repairs">The codes of the repairs that loading must make; none for a deck without damage.</param>
    public FeatureCorpus With(string name, Func<byte[]> build, params string[] repairs)
    {
        _generated.Add(GeneratedPrefix + name, (repairs, build));
        return this;
    }

    /// <summary>The IDs of the files that the manifest lists.</summary>
    public IEnumerable<string> Ids()
    {
        return Files().Select(static file => file.Id);
    }

    /// <summary>The IDs of the listed files that load without a repair.</summary>
    public IEnumerable<string> UndamagedIds()
    {
        return Files().Where(static file => file.Repairs.Count == 0).Select(static file => file.Id);
    }

    public IReadOnlyList<FeatureFile> Files()
    {
        using JsonDocument manifest = Read();
        return
        [
            .. manifest.RootElement.GetProperty("files").EnumerateArray().Select(static file => new FeatureFile(
                file.GetProperty("id").GetString()!,
                file.TryGetProperty("sha256", out JsonElement hash) ? hash.GetString() : null,
                file.TryGetProperty("repairs", out JsonElement repairs) ? [.. repairs.EnumerateArray().Select(static code => code.GetString()!)] : [])),
        ];
    }

    /// <summary>Gives the bytes of a listed file; the test is inconclusive when the corpus was not fetched.</summary>
    public byte[] ReadAllBytes(string id)
    {
        if (_generated.TryGetValue(id, out (string[] Repairs, Func<byte[]> Build) deck))
        {
            return deck.Build();
        }

        CorpusFile file = Corpus.Default.Get(id);
        if (!file.IsCached)
        {
            Assert.Inconclusive(id + " is not in the cache; run: " + Corpus.FetchCommand);
        }

        return file.ReadAllBytes();
    }

    /// <summary>Every case has a file, every file has a case and a license, and the hashes are those of the corpus. In update mode the manifest is written first.</summary>
    public void AssertManifest()
    {
        if (SnapshotMode.IsUpdateMode())
        {
            Update();
        }

        using JsonDocument manifest = Read();
        IReadOnlyList<FeatureFile> files = Files();
        string[] ids = [.. files.Select(static file => file.Id)];
        Assert.AreSequenceEqual([.. ids.Distinct().Order(StringComparer.Ordinal)], ids, "The files are not sorted, or one is there twice.");
        Assert.AreSequenceEqual([.. _generated.Keys.Order(StringComparer.Ordinal)], [.. ids.Where(static id => id.StartsWith(GeneratedPrefix, StringComparison.Ordinal))], "The decks that the tests build.");
        foreach (FeatureFile file in files)
        {
            if (file.IsGenerated)
            {
                Assert.AreSequenceEqual(_generated[file.Id].Repairs, [.. file.Repairs], file.Id);
            }
            else
            {
                Assert.AreEqual(Corpus.Default.Get(file.Id).Sha256, file.Sha256, file.Id);
            }
        }

        foreach (JsonElement file in manifest.RootElement.GetProperty("files").EnumerateArray())
        {
            Assert.IsNotEmpty(file.GetProperty("license").GetString()!, file.GetProperty("id").GetString()!);
            Assert.IsNotEmpty(file.GetProperty("producer").GetString()!, file.GetProperty("id").GetString()!);
        }

        SortedDictionary<string, string[]> cases = ReadCases(manifest);
        Dictionary<string, string> missing = ReadMissing(manifest);
        var tagged = cases.Values.SelectMany(static names => names).ToHashSet(StringComparer.Ordinal);
        Assert.IsEmpty(cases.Where(static pair => pair.Value.Length == 0).Select(static pair => pair.Key), "Cases without a file.");
        Assert.IsEmpty(tagged.Except(ids), "Files of a case that are not listed.");
        Assert.IsEmpty(ids.Except(tagged), "Files without a case.");
        Assert.IsEmpty(Cases.Where(name => !cases.ContainsKey(name) && !missing.ContainsKey(name)), "Cases that the manifest does not have.");
        Assert.IsEmpty(missing.Keys.Intersect(cases.Keys), "Cases that are missing and have a file.");
        Assert.IsEmpty(missing.Where(static pair => pair.Value.Length < 20).Select(static pair => pair.Key), "Missing cases without a reason.");
    }

    /// <summary>The manifest has every case that the schemas list, and no other than those and the ones of the area.</summary>
    public void AssertComplete()
    {
        var expected = SchemaCases!().Concat(Cases).ToHashSet(StringComparer.Ordinal);
        using JsonDocument manifest = Read();
        var listed = ReadCases(manifest).Keys.Concat(ReadMissing(manifest).Keys).ToHashSet(StringComparer.Ordinal);
        Assert.IsEmpty(expected.Except(listed), "Cases of the schemas that the manifest does not have.");
        Assert.IsEmpty(listed.Except(expected), "Cases that nothing asks for.");
    }

    /// <summary>A file holds the cases that name it.</summary>
    public void AssertCases(string id)
    {
        HashSet<string> tokens = Tokens(ReadAllBytes(id));
        using JsonDocument manifest = Read();
        Assert.IsEmpty(ReadCases(manifest).Where(pair => pair.Value.Contains(id) && !tokens.Contains(pair.Key)).Select(static pair => pair.Key), id + " does not hold these cases.");
    }

    /// <summary>A file is loaded with exactly the repairs of the manifest; written part by part, it differs from the input in nothing.</summary>
    public void AssertRoundTrip(string id)
    {
        AssertRoundTrip(id, ReadAllBytes(id), Format(id));
    }

    /// <summary>A package without damage is loaded without a repair; written part by part, it differs from the input in nothing.</summary>
    public static void AssertRoundTrip(string id, byte[] input, string format)
    {
        AssertRepairs(id, input, []);
        var options = new PowerSharp.SaveOptions { Pptx = new PptxSaveOptions { ForceRewrite = true } };
        IRoundTripSubject subject = RoundTripSubject.Create(format, LoadPackage, (presentation, output) => presentation.Save(output, presentation.SourceFormat ?? DocumentFormat.Pptx, options));
        RoundTripFileResult result = new RoundTripHarness(subject, PptxNormalizations.Profile).RunFile(id, input);
        Assert.AreEqual(RoundTripOutcome.Passed, result.Outcome, id + " " + result.SkipReason + "\n" + string.Join('\n', result.Failures.Take(20)));
    }

    /// <summary>A damaged file is repaired as the manifest says, and what is written then needs no repair and stays as it is.</summary>
    public void AssertRepaired(string id)
    {
        byte[] input = ReadAllBytes(id);
        AssertRepairs(id, input, _generated[id].Repairs);
        AssertRoundTrip(id, Rewrite(input), Format(id));
    }

    /// <summary>What is written has no schema error that the input does not have; a deck that the tests build has none, unless it is damaged.</summary>
    public void AssertSchema(string id)
    {
        SchemaSets sets = PackageSchemaTests.RequireAllSchemas();
        byte[] input = ReadAllBytes(id);
        var validator = new SchemaValidator(sets);

        // The schemas of some graphics are not published, or the graphic is unknown on purpose; the schema of the file format asks for a declaration all the same.
        SchemaFinding[] before = [.. validator.Validate(new MemoryStream(input)).Findings.Where(static finding => !IsUnknownGraphic(finding))];
        if (_generated.TryGetValue(id, out (string[] Repairs, Func<byte[]> Build) deck))
        {
            Assert.IsTrue(before.Length == 0 || deck.Repairs.Length > 0, id + ", as built:\n" + string.Join('\n', before.Take(15)));
        }

        HashSet<SchemaFindingKey> known = deck.Repairs is { Length: > 0 } ? [] : [.. before.Select(SchemaFindingKey.Of)];
        SchemaFinding[] errors = [.. validator.Validate(new MemoryStream(Rewrite(input))).Findings.Where(finding => !IsUnknownGraphic(finding) && !known.Contains(SchemaFindingKey.Of(finding)))];
        Assert.IsEmpty(errors, id + ", as written:\n" + string.Join('\n', errors.Take(15)));
    }

    /// <summary>Reads the schemas and validates a small deck, when the schemas are there.</summary>
    public static void CompileSchemas()
    {
        try
        {
            var deck = new FixtureDeck();
            deck.Slide(FixtureDeck.Shape(2));
            _ = new SchemaValidator(PackageSchemaTests.RequireAllSchemas()).Validate(new MemoryStream(deck.Build()));
        }
        catch (AssertInconclusiveException)
        {
            // Each test says so itself.
        }
    }

    /// <summary>Loads a package and writes every part of it from the model.</summary>
    public static byte[] Rewrite(byte[] input)
    {
        using Presentation presentation = LoadPackage(new MemoryStream(input, writable: false));
        using var output = new MemoryStream();
        presentation.Save(output, presentation.SourceFormat ?? DocumentFormat.Pptx, new PowerSharp.SaveOptions { Pptx = new PptxSaveOptions { ForceRewrite = true } });
        return output.ToArray();
    }

    private static bool IsUnknownGraphic(SchemaFinding finding)
    {
        return finding.Path.Contains("/a:graphicData[1]/", StringComparison.Ordinal) && finding.Message.EndsWith("element is not declared.", StringComparison.Ordinal);
    }

    private static Presentation LoadPackage(Stream input)
    {
        return Presentation.Load(input);
    }

    private static void AssertRepairs(string id, byte[] input, IEnumerable<string> expected)
    {
        var diagnostics = new CollectingDiagnosticsSink();
        using var presentation = Presentation.Load(new MemoryStream(input, writable: false), new PowerSharp.LoadOptions { Diagnostics = new DiagnosticsOptions { Sink = diagnostics } });

        // Content that nothing knows is kept as it is, which changes nothing in the file; the comparison after saving proves it.
        string[] codes =
        [
            .. presentation.LoadReport.Repairs.Select(static repair => repair.Code.ToString()).Where(static code => code != "PS2110")
                .Concat(diagnostics.Diagnostics.Select(static item => item.Code.ToString()).Where(s_repairsOfReaders.Contains)).Distinct().Order(StringComparer.Ordinal),
        ];
        Assert.AreEqual(string.Join(' ', expected), string.Join(' ', codes), id + ": " + string.Join("; ", presentation.LoadReport.Repairs.Select(static repair => repair.PartName + " " + repair.Description)));
    }

    private static string Format(string id)
    {
        return id.StartsWith(GeneratedPrefix, StringComparison.Ordinal) ? "pptx" : Corpus.Default.Get(id).Format;
    }

    private HashSet<string> Tokens(byte[] package)
    {
        var tokens = new HashSet<string>(StringComparer.Ordinal);
        foreach ((string part, XElement root) in MarkupTokens.Read(package))
        {
            MarkupTokens.Collect(root, tokens);
            Scan?.Invoke(part, root, tokens);
        }

        ScanPackage?.Invoke(package, tokens);
        return tokens;
    }

    private JsonDocument Read()
    {
        return JsonDocument.Parse(File.ReadAllBytes(ManifestPath));
    }

    private static SortedDictionary<string, string[]> ReadCases(JsonDocument manifest)
    {
        return new SortedDictionary<string, string[]>(
            manifest.RootElement.GetProperty("cases").EnumerateObject().ToDictionary(static property => property.Name, static property => property.Value.EnumerateArray().Select(static id => id.GetString()!).ToArray()),
            StringComparer.Ordinal);
    }

    private static Dictionary<string, string> ReadMissing(JsonDocument manifest)
    {
        return manifest.RootElement.GetProperty("missing").EnumerateArray()
            .SelectMany(static group => group.GetProperty("cases").EnumerateArray().Select(name => (Name: name.GetString()!, Reason: group.GetProperty("reason").GetString()!)))
            .ToDictionary(static pair => pair.Name, static pair => pair.Reason, StringComparer.Ordinal);
    }

    // Two files for a case, those of the store first and among them the ones that hold the most cases, so that the list of files stays short.
    private void Update()
    {
        lock (s_update)
        {
            JsonNode old = JsonNode.Parse(File.ReadAllBytes(ManifestPath))!;
            using JsonDocument manifest = Read();
            Dictionary<string, string> missing = ReadMissing(manifest);
            var wanted = new SortedSet<string>((SchemaCases?.Invoke() ?? []).Concat(Cases), StringComparer.Ordinal);
            var held = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
            foreach (CorpusFile file in Corpus.Query("not hostile and not malformed").Where(static file => s_formats.Contains(file.Format)))
            {
                Assert.IsTrue(file.IsCached, "The manifest is written from the whole corpus; " + file.Id + " is not in the cache.");
                held.Add(file.Id, [.. Tokens(file.ReadAllBytes()).Where(wanted.Contains)]);
            }

            foreach (string id in _generated.Keys)
            {
                held.Add(id, [.. Tokens(ReadAllBytes(id)).Where(wanted.Contains)]);
            }

            string[] order =
            [
                .. held.Keys.OrderBy(static id => id.StartsWith(GeneratedPrefix, StringComparison.Ordinal)).ThenByDescending(id => held[id].Count).ThenBy(static id => id, StringComparer.Ordinal),
            ];
            var used = new SortedSet<string>(StringComparer.Ordinal);
            StringBuilder text = new StringBuilder("{\n  \"description\": ").Append(Json((string)old["description"]!)).Append(",\n  \"files\": [\n");
            var cases = new StringBuilder();
            var chosen = wanted.ToDictionary(static name => name, name => order.Where(id => held[id].Contains(name)).Take(MaxFilesPerCase).ToList(), StringComparer.Ordinal);

            // A deck that was built for a case stays with it when files of the store hold it too: the deck goes to its rarest case.
            foreach (string id in _generated.Keys.Except(chosen.Values.SelectMany(static files => files)).Order(StringComparer.Ordinal).ToArray())
            {
                chosen[held[id].OrderBy(name => held.Values.Count(tokens => tokens.Contains(name))).ThenBy(static name => name, StringComparer.Ordinal).First()].Add(id);
            }

            foreach (string name in wanted)
            {
                List<string> files = chosen[name];
                used.UnionWith(files);
                if (files.Count > 0 || !missing.ContainsKey(name))
                {
                    cases.Append(cases.Length == 0 ? string.Empty : ",\n").Append("    ").Append(Json(name)).Append(": [").AppendJoin(", ", files.Select(Json)).Append(']');
                }
            }

            text.AppendJoin(",\n", used.Select(Describe)).Append("\n  ],\n  \"cases\": {\n").Append(cases).Append("\n  },\n  \"missing\": [");
            string[] still =
            [
                .. missing.Where(pair => wanted.Contains(pair.Key) && !held.Values.Any(tokens => tokens.Contains(pair.Key))).GroupBy(static pair => pair.Value, static pair => pair.Key, StringComparer.Ordinal)
                    .Select(static group => "\n    {\"cases\": [" + string.Join(", ", group.Order(StringComparer.Ordinal).Select(Json)) + "], \"reason\": " + Json(group.Key) + "}"),
            ];
            text.AppendJoin(",", still).Append(still.Length == 0 ? "]\n}\n" : "\n  ]\n}\n");
            File.WriteAllText(ManifestPath, text.ToString());
        }
    }

    private string Describe(string id)
    {
        if (_generated.TryGetValue(id, out (string[] Repairs, Func<byte[]> Build) deck))
        {
            string repairs = deck.Repairs.Length == 0 ? string.Empty : ", \"repairs\": [" + string.Join(", ", deck.Repairs.Select(Json)) + "]";
            return "    {\"id\": " + Json(id) + ", \"license\": \"MIT\", \"producer\": " + Json(Generator) + repairs + "}";
        }

        CorpusFile file = Corpus.Default.Get(id);
        using var group = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(Corpus.Default.ManifestDirectory, file.Group + ".json")));
        JsonElement entry = group.RootElement.GetProperty("entries").EnumerateArray().Single(entry => entry.GetProperty("id").GetString() == id);
        JsonElement producer = entry.GetProperty("producer");
        return "    {\"id\": " + Json(id) + ", \"sha256\": " + Json(file.Sha256) + ", \"license\": " + Json(entry.GetProperty("license").GetString()!) + ", \"producer\": "
            + Json(producer.GetProperty("application").GetString() + " " + producer.GetProperty("version").GetString() + " build " + producer.GetProperty("build").GetString()) + "}";
    }

    private static string Json(string text)
    {
        return JsonSerializer.Serialize(text, s_json);
    }
}

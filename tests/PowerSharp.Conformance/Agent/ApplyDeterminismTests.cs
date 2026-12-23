// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Conformance.Determinism;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;
using PowerSharp.Testing.Corpus;
using CorpusApi = PowerSharp.Testing.Corpus.Corpus;

namespace PowerSharp.Conformance.Agent;

/// <summary>
/// Applying recorded batches gives byte-identical saves, twice in one process and in a child process with another environment (T38.11.07; FR-AIX-036). The hashes of
/// <see cref="Subject"/> are compared across the RIDs by the weekly determinism job (T36.16.03).
/// </summary>
/// <remarks>
/// A recording is <c>Agent/Recordings/&lt;deck&gt;.json</c>, a request as an agent sends it, with the refs of one deck: <c>minimal</c> for the minimal deck and otherwise the name of a
/// team-authored corpus deck. The other corpus decks get a batch made from their first shapes. The clock is fixed, as FR-TST-281 asks; new identifiers come from the default
/// seed, which is made from the deck.
/// </remarks>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("FR-AIX-036")]
public sealed class ApplyDeterminismTests
{
    private const string Group = "team-authored/";
    private const string Minimal = "minimal";
    private const string ResourcePrefix = "Recordings/";

    private static readonly Lazy<Dictionary<string, string>> s_recordings = new(ReadRecordings);

    /// <summary>Gets the subject: the batch of a deck applied to it, and the save.</summary>
    internal static DeterminismSubject Subject { get; } = new("apply", Apply);

    [TestMethod]
    public void Recordings_NameADeckOfTheCorpus()
    {
        HashSet<string> known = [Minimal, .. Team().Select(static file => file.Id[Group.Length..])];

        string[] names = [.. Resources()];

        Assert.IsGreaterThan(1, names.Length);
        Assert.IsEmpty(names.Except(known), "No such deck: " + string.Join(", ", names.Except(known)));
    }

    [TestMethod]
    [Timeout(900_000, CooperativeCancellation = true)]
    public void RecordedBatch_OnTheMinimalDeck_SavesTheSameBytes()
    {
        Assert.IsNull(DeterminismHarness.Run(Subject, [(Minimal, MinimalPptx.Transitional())]));
    }

    [TestMethod]
    [Timeout(900_000, CooperativeCancellation = true)]
    public void RecordedAndGeneratedBatches_OnTheCorpusDecks_SaveTheSameBytes()
    {
        (string, byte[])[] inputs = [.. Team().Where(static file => file.IsCached).Select(static file => (file.Id, file.ReadAllBytes()))];
        if (inputs.Length == 0)
        {
            Assert.Inconclusive("The corpus cache holds no team-authored deck (corpus fetch has not run).");
        }

        Assert.IsNull(DeterminismHarness.Run(Subject, inputs));
    }

    /// <summary>Applies the recorded batch of a deck, or a generated one, and saves. A recorded batch that is refused is an error: a refusal would compare nothing.</summary>
    internal static byte[] Apply(byte[] input)
    {
        return s_recordings.Value.TryGetValue(Convert.ToHexStringLower(SHA256.HashData(input)), out string? recorded) ? ApplyRecorded(input, recorded) : ApplyToShapesOfTheDeck(input);
    }

    private static byte[] ApplyRecorded(byte[] input, string batch)
    {
        using Presentation presentation = Load(input);
        ApplyResult result = new OperationEngine(OperationRegistry.Core).ApplyJson(presentation, batch);
        return result.Status == ApplyStatus.Applied
            ? Save(presentation)
            : throw new InvalidOperationException("The recorded batch was not applied: " + batch + " " + string.Join("; ", result.Errors.Select(static error => error.ToString())));
    }

    // Turns, flips and aligns the first two shapes of each slide that has two. A refusal is part of the output, which must be the same too.
    private static byte[] ApplyToShapesOfTheDeck(byte[] input)
    {
        using Presentation presentation = Load(input);
        var engine = new OperationEngine(OperationRegistry.Core);
        var outcomes = new StringBuilder();
        foreach (Slide slide in presentation.Slides.ToArray())
        {
            Shape[] shapes = [.. slide.Shapes.Shapes.Where(static s => s is AutoShape).Take(2)];
            if (shapes.Length < 2)
            {
                continue;
            }

            string Ref(Shape shape)
            {
                return string.Create(CultureInfo.InvariantCulture, $"slide:{slide.Id}/shape:{shape.Id}");
            }

            string batch = $$"""
                { "ops": [ { "op": "setRotation", "target": "{{Ref(shapes[0])}}", "degrees": 15 },
                  { "op": "setFlip", "target": "{{Ref(shapes[1])}}", "toggle": true, "horizontal": true },
                  { "op": "alignShapes", "targets": [ "{{Ref(shapes[0])}}", "{{Ref(shapes[1])}}" ], "alignment": "top", "relativeTo": "slide", "bounds": "rotatedFrame" } ] }
                """;
            outcomes.Append(engine.ApplyJson(presentation, batch).Status).Append(';');
        }

        return [.. Save(presentation), .. Encoding.UTF8.GetBytes(outcomes.ToString())];
    }

    // By the SHA-256 of the deck, because a subject sees only its input.
    private static Dictionary<string, string> ReadRecordings()
    {
        var hashes = Team().ToDictionary(static file => file.Id[Group.Length..], static file => file.Sha256, StringComparer.Ordinal);
        hashes.Add(Minimal, Convert.ToHexStringLower(SHA256.HashData(MinimalPptx.Transitional())));
        var recordings = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (string name in Resources())
        {
            if (hashes.TryGetValue(name, out string? hash))
            {
                using var reader = new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream(ResourcePrefix + name + ".json")!, Encoding.UTF8);
                recordings.Add(hash, reader.ReadToEnd());
            }
        }

        return recordings;
    }

    private static IEnumerable<string> Resources()
    {
        return Assembly.GetExecutingAssembly().GetManifestResourceNames().Where(static name => name.StartsWith(ResourcePrefix, StringComparison.Ordinal)).Select(static name => name[ResourcePrefix.Length..^".json".Length]);
    }

    private static IEnumerable<CorpusFile> Team()
    {
        return CorpusApi.Query("format:pptx and not malformed and not hostile").Where(static file => file.Id.StartsWith(Group, StringComparison.Ordinal));
    }

    private static Presentation Load(byte[] input)
    {
        return Presentation.Load(
            new MemoryStream(input, writable: false),
            new LoadOptions
            {
                Format = DocumentFormat.Pptx,
                TimeProvider = new TestClock(),
                MaxDegreeOfParallelism = EnvironmentVariation.CurrentMaxDegreeOfParallelism,
            });
    }

    private static byte[] Save(Presentation presentation)
    {
        using var output = new MemoryStream();
        presentation.Save(output, DocumentFormat.Pptx, new SaveOptions { TimeProvider = new TestClock() });
        return output.ToArray();
    }
}

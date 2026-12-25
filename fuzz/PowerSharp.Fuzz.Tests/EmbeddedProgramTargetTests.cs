// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Fuzz.Targets;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Fuzz.Tests;

/// <summary>
/// Tests of the fuzz target of the embedded font program loaders (T12.28.03, FR-LYT-435, TR-LYT-002): bare CFF programs
/// (<see cref="FontFace.LoadCff"/>) and sfnt programs loaded with the tolerance for embedded programs (FR-LYT-031) with caller metric
/// overrides (FR-LYT-032). The seeds are checked against what the subsets were written to hold, so that a campaign starts from programs
/// that reach the repairs and the lookups, and the target is run for a short seeded campaign. The one-CPU-hour campaign of the task is
/// not part of the tests.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-LYT-435")]
[Requirement("TR-LYT-002")]
public sealed class EmbeddedProgramTargetTests
{
    private const string Name = "embedded-programs";

    private static IFuzzTarget Target()
    {
        Assert.IsTrue(TargetRegistry.CreateDefault().TryGet(Name, out IFuzzTarget? target), "The target is not registered.");
        return target;
    }

    // The tags of the table directory of an sfnt font, read from the bytes.
    private static List<string> Tags(ReadOnlySpan<byte> font)
    {
        List<string> tags = [];
        int count = (font[4] << 8) | font[5];
        for (int i = 0; i < count; i++)
        {
            tags.Add(System.Text.Encoding.ASCII.GetString(font.Slice(12 + (16 * i), 4)));
        }

        return tags;
    }

    private static FontFace Face(ReadOnlyMemory<byte> program)
    {
        return FontFace.Load(program, new FontLoadOptions { Tolerance = FontTolerance.Embedded })[0];
    }

    private static List<string> Codes(byte[] program, bool bare)
    {
        Collector faults = new();
        var options = new FontLoadOptions { Tolerance = FontTolerance.Embedded, Diagnostics = faults };
        if (bare)
        {
            _ = FontFace.LoadCff(program, options);
        }
        else
        {
            Assert.IsNotEmpty(FontFace.Load(program, options));
        }

        return faults.Messages;
    }

    private sealed class Collector : IDiagnosticsSink
    {
        public List<string> Messages { get; } = [];

        public DiagnosticAction Report(Diagnostic diagnostic)
        {
            Messages.Add(diagnostic.Code.Value + " " + string.Join(" ", diagnostic.Arguments.Select(static a => a.Key + "=" + a.Value)));
            return DiagnosticAction.Continue;
        }
    }

    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    public void CreateDefault_RegistersTheTargetForFontsWithDeterminism()
    {
        IFuzzTarget target = Target();

        Assert.AreEqual(FuzzInputFormat.Font, target.InputFormat);
        Assert.IsTrue(target.CheckDeterminism);
        Assert.IsNotEmpty(target.Dictionary);
    }

    [TestMethod]
    public void Seeds_AreSubsetsAndDamagedSubsetsBelowTheDefaultInputLength()
    {
        IFuzzTarget target = Target();

        Assert.HasCount(12, target.Seeds);
        for (int i = 0; i < target.Seeds.Count; i++)
        {
            Assert.IsNotEmpty(target.Seeds[i].ToArray(), $"seed {i} is empty.");
            Assert.IsLessThanOrEqualTo(FontContainers.SeedLimit, target.Seeds[i].Length, $"seed {i} would be cut by the engine.");
        }
    }

    [TestMethod]
    public void SubsetSeeds_KeepTheGlyphsOfTheFontTheyWereMadeFrom()
    {
        IFuzzTarget target = Target();

        // Seeds 0 and 2 are the TrueType and CFF subsets with their glyph IDs retained: A is glyph 1 and has the triangle of the seed font
        // (the points (100, 0), (300, 700), (500, 0)).
        foreach (int seed in new[] { 0, 2 })
        {
            FontFace face = Face(target.Seeds[seed]);
            Assert.IsGreaterThanOrEqualTo(7, face.GlyphCount, $"seed {seed}");
            Assert.AreEqual(new RectangleF(100, 0, 400, 700), face.GetOutline(1).Bounds, $"seed {seed}");
            Assert.AreEqual(700, face.GetGlyphMetrics(1).Advance, $"seed {seed}");
        }

        // Seed 1 is seed 0 without cmap, name, OS/2 and post, as a PDF writer leaves a TrueType subset.
        FontFace stripped = Face(target.Seeds[1]);
        CollectionAssert.AreEquivalent(new[] { "glyf", "head", "hhea", "hmtx", "loca", "maxp", "vhea", "vmtx" }, Tags(target.Seeds[1].Span).Where(static t => t != "cvt " && t != "fpgm" && t != "prep" && t != "gasp").ToArray());
        Assert.AreEqual(new RectangleF(100, 0, 400, 700), stripped.GetOutline(1).Bounds);
    }

    [TestMethod]
    public void BareSeeds_LoadWithTheLookupsOfTheirProgram()
    {
        IFuzzTarget target = Target();

        // Seed 4: the CFF table of the name-keyed subset (Type1C), whose A keeps glyph 1.
        var typeOneC = FontFace.LoadCff(target.Seeds[4].ToArray());
        Assert.AreEqual(new RectangleF(100, 0, 400, 700), typeOneC.GetOutline(1).Bounds);

        // Seed 5: the CID-keyed subset of glyphs 1, 3 and 4 without retained IDs, renumbered 1, 2 and 3: the CIDs of the charset (1 to 5 in
        // the source program) are those of the kept glyphs.
        var cid = FontFace.LoadCff(target.Seeds[5].ToArray());
        Assert.AreEqual(4, cid.GlyphCount, ".notdef and the three kept glyphs.");
        Assert.IsTrue(cid.TryGetGlyphByCid(1, out ushort first));
        Assert.AreEqual(1, first);

        // Seed 7: the supplement maps code 97 to the glyph that the string 391 names (glyph 4 of the program).
        var supplemented = FontFace.LoadCff(target.Seeds[7].ToArray());
        Assert.IsTrue(supplemented.TryGetGlyphByCode(97, out ushort byCode));
        Assert.AreEqual(4, byCode);
    }

    [TestMethod]
    public void DamagedSeeds_AreRepairedWithOneFaultForEachDamage()
    {
        IFuzzTarget target = Target();

        // Seeds 0 to 3 and 8 to 11 are sfnt programs; the undamaged ones report nothing that was not written away on purpose.
        Assert.IsEmpty(Codes(target.Seeds[0].ToArray(), bare: false));
        string missingHead = string.Join('\n', Codes(target.Seeds[8].ToArray(), bare: false));
        string missingMetrics = string.Join('\n', Codes(target.Seeds[9].ToArray(), bare: false));
        string shortGlyf = string.Join('\n', Codes(target.Seeds[10].ToArray(), bare: false));
        string badChecksum = string.Join('\n', Codes(target.Seeds[11].ToArray(), bare: false));

        StringAssert.Contains(missingHead, "PS1202");
        StringAssert.Contains(missingHead, "head");
        StringAssert.Contains(missingMetrics, "hmtx");
        StringAssert.Contains(shortGlyf, "glyf");
        StringAssert.Contains(badChecksum, "hmtx");
    }

    [TestMethod]
    public void Metrics_AreDeterministicAndCoverTheExtremes()
    {
        List<EmbeddedMetrics> all = [];
        for (int i = 0; i < 4000; i++)
        {
            byte[] program = BitConverter.GetBytes(i);
            var metrics = EmbeddedMetrics.FromProgram(program);
            Assert.AreEqual(metrics.Label, EmbeddedMetrics.FromProgram(program).Label, "The overrides of a program are the same every time.");
            all.Add(metrics);
        }

        int none = all.Count(static m => m.Overrides is null);
        Assert.IsGreaterThan(800, none, "A quarter of the programs load without overrides.");
        Assert.IsLessThan(1200, none);
        Assert.IsTrue(all.Any(static m => m.Overrides?.Ascent == int.MaxValue), "ascent int.MaxValue");
        Assert.IsTrue(all.Any(static m => m.Overrides?.Descent == int.MinValue), "descent int.MinValue");
        Assert.IsTrue(all.Any(static m => m.Overrides?.Advances?.Values.Contains(int.MaxValue) == true), "advance int.MaxValue");
        Assert.IsTrue(all.Any(static m => m.Overrides?.Advances?.ContainsKey(ushort.MaxValue) == true), "glyph 65535");
        Assert.IsTrue(all.Any(static m => m.Overrides?.FamilyName == "\uD800"), "a lone surrogate as the family name");
    }

    [TestMethod]
    public void Metrics_Check_AcceptsAFaceLoadedWithThemAndRefusesOneLoadedWithout()
    {
        byte[] seed = Target().Seeds[1].ToArray();
        int refused = 0;
        for (int i = 0; i < 400; i++)
        {
            var metrics = EmbeddedMetrics.FromProgram(BitConverter.GetBytes(i));
            if (metrics.Overrides is null)
            {
                continue;
            }

            FontFace with = FontFace.Load(seed, new FontLoadOptions { Tolerance = FontTolerance.Embedded, Metrics = metrics.Overrides })[0];
            metrics.Check(with);

            FontFace without = FontFace.Load(seed, new FontLoadOptions { Tolerance = FontTolerance.Embedded })[0];
            try
            {
                metrics.Check(without);
            }
            catch (InvalidOperationException)
            {
                refused++;
            }
        }

        Assert.IsGreaterThan(100, refused, "Most overrides change what the face says, so Check must notice that they are missing.");
    }

    [TestMethod]
    public void Seeds_AndTinyInputs_PassTheOracle()
    {
        IFuzzTarget target = Target();
        List<ReadOnlyMemory<byte>> inputs = [.. target.Seeds, ReadOnlyMemory<byte>.Empty, new byte[1], new byte[2], new byte[12], new byte[48], new byte[4096]];
        foreach (ReadOnlyMemory<byte> input in inputs)
        {
            FuzzExecution execution = Engine.RunInput(target, input.Span);

            Assert.IsNull(execution.Verdict.Primary, $"{execution.Verdict.Primary?.Kind} {execution.Verdict.Primary?.Message}");
        }
    }

    [TestMethod]
    public void Seeds_ProduceFacesAndGarbageProducesNone()
    {
        IFuzzTarget target = Target();

        foreach (ReadOnlyMemory<byte> seed in target.Seeds.Take(8))
        {
            FuzzExecution execution = Engine.RunInput(target, seed.Span);
            Assert.AreEqual(TextInput.Ok, execution.Result.Outcome);
            Assert.IsGreaterThan(0, execution.Result.Elements);
        }

        Assert.AreEqual(FontProbe.NoFace, Engine.RunInput(target, new byte[64]).Result.Outcome);
    }

    [TestMethod]
    [TestCategory(TestCategories.Fuzz)]
    public void ShortCampaign_FindsNothingAndGrowsTheCorpus()
    {
        IFuzzTarget target = Target();

        FuzzCampaignResult result = new Engine().Run(target, new FuzzCampaignOptions { Seed = 20261217, MaxInputs = 1500, MaxDuration = TimeSpan.FromSeconds(90) });

        Assert.IsEmpty(result.Findings.Select(static f => $"{f.Kind} {f.Message}").ToArray());
        Assert.IsGreaterThan(target.Seeds.Count, result.Corpus.Count, "The target found no new behaviour in 1,500 inputs.");
    }
}

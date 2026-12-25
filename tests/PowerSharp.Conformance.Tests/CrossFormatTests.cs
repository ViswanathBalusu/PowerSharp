// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Text;
using System.Xml.Linq;
using PowerSharp.Conformance.RoundTrip;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;
using PowerSharp.Testing.Harness;
using PowerSharp.Testing.Reporting;
using PowerSharp.Testing.Snapshots;

namespace PowerSharp.Conformance.Tests;

/// <summary>
/// The harness of the round trips through other formats (T36.25.01, FR-TST-096) over steps that convert nothing: the file in the middle is the package with a mark in front, and the
/// steps lose what a test tells them to lose.
/// </summary>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("FR-TST-096")]
public sealed class CrossFormatTests
{
    private const string Slide = "ppt/slides/slide1.xml";
    private const string Glow = "<a:effectLst><a:glow rad=\"63500\"><a:srgbClr val=\"FF0000\"/></a:glow></a:effectLst>";
    private const string Tags = "application/vnd.openxmlformats-officedocument.presentationml.tags+xml";
    private const string TagsRelationship = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/tags";

    private static readonly byte[] s_mark = "PPT "u8.ToArray();

    private static readonly CrossFormatProfile s_profile = CrossFormatProfile.Parse("test", """
        {
          "schemaVersion": 1,
          "chain": ["pptx", "ppt", "pptx"],
          "description": "Rules of these tests.",
          "rules": [
            { "id": "NR-22-93", "losses": ["PS2259"], "relationships": ["/tags"], "kinds": ["MissingRelationship"], "description": "The relationship is lost", "justification": "As the part." },
            { "id": "NR-22-92", "losses": ["PS2259"], "parts": ["presentationml.tags+xml"], "kinds": ["MissingPart"], "description": "Tags are lost", "justification": "No place." },
            { "id": "NR-22-91", "losses": ["PS2241:effect.glow", "PS2250"], "elements": ["a:effectLst"], "description": "A glow is lost", "justification": "No record." },
            { "id": "NR-22-94", "elements": ["p:cNvPr"], "attributes": ["id"], "description": "Shapes have other numbers", "justification": "The format numbers them itself." }
          ]
        }
        """);

    private static readonly Lazy<byte[]> s_deck = new(BuildDeck);

    private static byte[] BuildDeck()
    {
        OpcBuilder builder = MinimalPptx.CreateBuilder();
        OpcPart slide = builder.Parts.Single(static part => part.PartName == MinimalPptx.SlidePartName);
        const string Shape = "<p:sp><p:nvSpPr><p:cNvPr id=\"7\" name=\"Box\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr><a:noFill/>" + Glow + "</p:spPr></p:sp>";
        OpcPart changed = new(slide.PartName, slide.ContentType, slide.Xml!.Replace("</p:spTree>", Shape + "</p:spTree>", StringComparison.Ordinal));
        foreach (OpcRelationship relationship in slide.Relationships)
        {
            changed.Relationships.Add(relationship);
        }

        changed.AddRelationship(TagsRelationship, "../tags/tag1.xml", id: "rId41");
        builder.Parts[builder.Parts.IndexOf(slide)] = changed;
        builder.AddPart("/ppt/tags/tag1.xml", Tags, "<p:tagLst xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\"><p:tag name=\"A\" val=\"1\"/></p:tagLst>");
        return builder.Build();
    }

    // A chain whose second step loses something, and whose first step reports it or not.
    private static CrossFormatRoundTrip Chain(Func<byte[], byte[]> lose, params string[] losses)
    {
        return new CrossFormatRoundTrip(
            [
                new("pptx", "ppt", (input, reported) =>
                {
                    foreach (string loss in losses)
                    {
                        reported.Add(loss);
                    }

                    return [.. s_mark, .. input];
                }),
                new("ppt", "pptx", (input, _) =>
                {
                    CollectionAssert.AreEqual(s_mark, input[..s_mark.Length], "The second step gets the file of the first.");
                    return lose(input[s_mark.Length..]);
                }),
            ],
            s_profile);
    }

    private static byte[] Edit(byte[] package, string entry, string find, string replace)
    {
        return Rezip(package, (name, data) => name != entry ? data : Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(data).Replace(find, replace, StringComparison.Ordinal)));
    }

    private static byte[] Rezip(byte[] package, Func<string, byte[], byte[]?> edit)
    {
        using MemoryStream output = new();
        using (ZipArchive source = new(new MemoryStream(package), ZipArchiveMode.Read))
        using (ZipArchive target = new(output, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (ZipArchiveEntry entry in source.Entries)
            {
                using MemoryStream data = new();
                using (Stream stream = entry.Open())
                {
                    stream.CopyTo(data);
                }

                if (edit(entry.FullName, data.ToArray()) is { } changed)
                {
                    ZipArchiveEntry copy = target.CreateEntry(entry.FullName, CompressionLevel.NoCompression);
                    copy.LastWriteTime = new DateTimeOffset(1980, 1, 1, 0, 0, 0, TimeSpan.Zero);
                    using Stream stream = copy.Open();
                    stream.Write(changed);
                }
            }
        }

        return output.ToArray();
    }

    private static byte[] LoseGlow(byte[] package)
    {
        return Edit(package, Slide, Glow, string.Empty);
    }

    [TestMethod]
    public void ChainThatLosesNothing_PassesWithoutARule()
    {
        CrossFormatFileResult result = Chain(static package => package).RunFile("deck", s_deck.Value);

        Assert.AreEqual(RoundTripOutcome.Passed, result.Result.Outcome, string.Join('\n', result.Result.Failures));
        Assert.IsEmpty(result.Result.AcceptedCounts);
    }

    [TestMethod]
    public void ReportedLoss_IsAcceptedAndCountedByItsRule()
    {
        CrossFormatReport report = Chain(static package => Edit(LoseGlow(package), Slide, "id=\"7\"", "id=\"1025\""), "PS2241:effect.glow", "PS2243:line.dash")
            .RunFiles(new KeyValuePair<string, byte[]>("one", s_deck.Value), new KeyValuePair<string, byte[]>("two", s_deck.Value));

        report.AssertSucceeded();
        Assert.AreEqual("NR-22-91=2 NR-22-94=2", string.Join(' ', report.LossesByRule.Select(static count => count.Key + "=" + count.Value)));
        Assert.AreEqual("PS2241:effect.glow PS2243:line.dash", string.Join(' ', report.Files[0].ReportedLosses));
        Assert.AreEqual("PS2243:line.dash", string.Join(' ', report.Files[0].UnseenLosses));
        Assert.Contains("\nNR-22-91: 2 in 2 files: A glow is lost", report.ToString());
    }

    [TestMethod]
    [Requirement("FR-TST-481")]
    public void Report_AsSarif_MatchesTheGoldenFile()
    {
        CrossFormatReport report = Chain(
            static package => Edit(Edit(LoseGlow(package), Slide, "id=\"7\"", "id=\"1025\""), Slide, "name=\"Other\"", "name=\"Lost\""), "PS2241:effect.glow")
            .RunFiles(new KeyValuePair<string, byte[]>("accepted", s_deck.Value), new KeyValuePair<string, byte[]>("failed", Edit(s_deck.Value, Slide, "name=\"Box\"", "name=\"Other\"")));

        Snapshot.Match(SarifLog.Create(report.ToSarif(new Dictionary<string, string> { ["PowerSharp"] = "0.0.0" })).ToJson(), extension: ".json");
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("PS2241:effect.softEdge")]
    [DataRow("PS22410:effect.glow")]
    public void LossThatNoStepReported_Fails(string? reported)
    {
        CrossFormatFileResult result = Chain(LoseGlow, reported is null ? [] : [reported]).RunFile("deck", s_deck.Value);

        Assert.AreEqual(RoundTripOutcome.Failed, result.Result.Outcome);
        RoundTripFinding finding = result.Result.Failures.Single();
        Assert.AreEqual("PSH-RT-004 MissingElement", finding.RuleId + " " + finding.Kind);
        Assert.EndsWith("a:effectLst", finding.Path!);
    }

    [TestMethod]
    public void CodeWithoutAFeature_StandsForEachFeatureOfTheCode()
    {
        Assert.AreEqual(RoundTripOutcome.Passed, Chain(LoseGlow, "PS2250:text.caps").RunFile("deck", s_deck.Value).Result.Outcome);
    }

    [TestMethod]
    public void DifferenceOutsideTheRules_FailsNextToAcceptedOnes()
    {
        CrossFormatFileResult result = Chain(static package => Edit(Edit(LoseGlow(package), Slide, "id=\"7\"", "id=\"8\""), Slide, "name=\"Box\"", "name=\"Shape\""), "PS2241:effect.glow")
            .RunFile("deck", s_deck.Value);

        Assert.AreEqual(RoundTripOutcome.Failed, result.Result.Outcome);
        Assert.EndsWith("p:cNvPr@name", result.Result.Failures.Single().Path!);
        Assert.AreEqual(1, result.Result.AcceptedCounts["NR-22-91"]);
        Assert.AreEqual(1, result.Result.AcceptedCounts["NR-22-94"]);
    }

    [TestMethod]
    public void LostPartAndItsRelationship_AreAcceptedByTheirRules()
    {
        static byte[] LoseTags(byte[] package)
        {
            byte[] without = Rezip(package, static (name, data) => name == "ppt/tags/tag1.xml" ? null : data);
            without = Edit(without, "[Content_Types].xml", "<Override PartName=\"/ppt/tags/tag1.xml\" ContentType=\"" + Tags + "\"/>", string.Empty);
            return Rezip(without, static (name, data) =>
            {
                if (name != "ppt/slides/_rels/slide1.xml.rels")
                {
                    return data;
                }

                var relationships = XElement.Parse(Encoding.UTF8.GetString(data).TrimStart('\uFEFF'));
                relationships.Elements().Single(static relationship => (string?)relationship.Attribute("Id") == "rId41").Remove();
                return Encoding.UTF8.GetBytes(relationships.ToString(System.Xml.Linq.SaveOptions.DisableFormatting));
            });
        }

        RoundTripFileResult accepted = Chain(LoseTags, "PS2259:customXml").RunFile("deck", s_deck.Value).Result;
        RoundTripFileResult refused = Chain(LoseTags).RunFile("deck", s_deck.Value).Result;

        Assert.AreEqual(RoundTripOutcome.Passed, accepted.Outcome, string.Join('\n', accepted.Failures));
        Assert.AreEqual(1, accepted.AcceptedCounts["NR-22-92"]);
        Assert.AreEqual(1, accepted.AcceptedCounts["NR-22-93"]);
        Assert.AreEqual("PSH-RT-001 PSH-RT-003", string.Join(' ', refused.Failures.Select(static finding => finding.RuleId)));
    }

    [TestMethod]
    public void StepThatThrows_FailsAndOneThatRefuses_IsNotSupported()
    {
        RoundTripFileResult thrown = Chain(static _ => throw new InvalidOperationException("broken")).RunFile("deck", s_deck.Value).Result;
        CrossFormatReport refused = Chain(static _ => throw new FeatureNotSupportedException(DiagnosticCode.Parse("PS2241"), "not yet")).RunFiles(new KeyValuePair<string, byte[]>("deck", s_deck.Value));

        Assert.AreEqual(RoundTripOutcome.Failed, thrown.Outcome);
        Assert.AreEqual("PSH-RT-008 ppt to pptx", thrown.Failures.Single().RuleId + " " + thrown.Failures.Single().Kind);
        Assert.AreEqual(RoundTripOutcome.NotSupported, refused.Files.Single().Result.Outcome);
        Assert.IsFalse(refused.Results.IsSuccess);
    }

    [TestMethod]
    public void OutputThatIsNoPackage_OrChangesFromRunToRun_Fails()
    {
        int run = 0;
        RoundTripFileResult unstable = Chain(package => Edit(package, Slide, "id=\"7\"", "id=\"" + (++run + 20) + "\"")).RunFile("deck", s_deck.Value).Result;
        RoundTripFileResult unreadable = Chain(static _ => [1, 2, 3]).RunFile("deck", s_deck.Value).Result;

        Assert.AreEqual("PSH-RT-006", unstable.Failures.Single().RuleId);
        Assert.AreEqual("PSH-RT-009", unreadable.Failures.Single().RuleId);
    }

    [TestMethod]
    public void Steps_ThatAreNoChainOfTheProfile_AreRefused()
    {
        static FormatConversion Step(string from, string to)
        {
            return new FormatConversion(from, to, static (input, _) => input);
        }

        Assert.ThrowsExactly<ArgumentException>(static () => new CrossFormatRoundTrip([Step("pptx", "pptx")], s_profile));
        Assert.ThrowsExactly<ArgumentException>(static () => new CrossFormatRoundTrip([Step("pptx", "ppt"), Step("odp", "pptx")], s_profile));
        Assert.ThrowsExactly<ArgumentException>(static () => new CrossFormatRoundTrip([Step("pptx", "ppt"), Step("ppt", "odp")], s_profile));
        Assert.ThrowsExactly<ArgumentException>(static () => new CrossFormatRoundTrip([Step("pptx", "odp"), Step("odp", "pptx")], s_profile));
    }

    [TestMethod]
    [DataRow("pptx-ppt", "ppt", "NR-22-")]
    [DataRow("pptx-odp", "odp", "NR-23-")]
    public void ProfileOfTheRepository_HasRulesOfItsChapterWithTheirRequirements(string name, string middle, string prefix)
    {
        var profile = CrossFormatProfile.Load(name);

        CollectionAssert.AreEqual(new[] { "pptx", middle, "pptx" }, profile.Chain.ToArray());
        Assert.IsNotEmpty(profile.Rules);
        foreach (CrossFormatRule rule in profile.Rules)
        {
            Assert.StartsWith(prefix, rule.Id);
            Assert.MatchesRegex("FR-[A-Z]+-[0-9]{3}", rule.Justification, rule.Id);
        }

        // What these rules accept, a PPTX round trip must not lose.
        Assert.IsFalse(NormalizationProfile.Default.Rules.Any(rule => rule.Id.StartsWith(prefix, StringComparison.Ordinal)));
    }

    [TestMethod]
    [DataRow("{", "test: ")]
    [DataRow("""{ "schemaVersion": 1, "chain": [], "description": "d", "rules": [], "other": 1 }""", "other")]
    [DataRow("""{ "schemaVersion": 1, "chain": [], "description": "d", "rules": [{ "id": "22-01", "elements": ["a:ln"], "description": "d", "justification": "j" }] }""", "NR-22-01")]
    [DataRow("""{ "schemaVersion": 1, "chain": [], "description": "d", "rules": [{ "id": "NR-22-01", "elements": ["a:ln"], "description": "d", "justification": " " }] }""", "justification")]
    [DataRow("""{ "schemaVersion": 1, "chain": [], "description": "d", "rules": [{ "id": "NR-22-01", "losses": ["PS2241"], "description": "d", "justification": "j" }] }""", "accepts everything")]
    [DataRow("""{ "schemaVersion": 1, "chain": [], "description": "d", "rules": [{ "id": "NR-36-01", "elements": ["a:ln"], "description": "d", "justification": "j" }] }""", "twice")]
    public void ProfileThatIsWrong_IsRefusedWithTheReason(string json, string reason)
    {
        Assert.Contains(reason, Assert.ThrowsExactly<CrossFormatProfileException>(() => CrossFormatProfile.Parse("test", json)).Message);
    }
}

// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Xml;
using PowerSharp.Fuzz.Mutators;
using PowerSharp.Fuzz.Tests.Fixtures;
using PowerSharp.Testing;

namespace PowerSharp.Fuzz.Tests;

/// <summary>Tests of the XML mutator of T36.06.05 (FR-TST-212, TR-TST-004).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class XmlMutatorTests
{
    private const int MaxLength = 1 << 16;

    private const string Slide =
        "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\n"
        + "<p:sld xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\" xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\">"
        + "<p:cSld name=\"s\"><p:spTree><p:nvGrpSpPr><p:cNvPr id=\"1\" name=\"\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr>"
        + "<p:sp><p:nvSpPr><p:cNvPr id=\"2\" name=\"T\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr><a:xfrm rot=\"0\"><a:off x=\"0\" y=\"0\"/><a:ext cx=\"914400\" cy=\"914400\"/></a:xfrm>"
        + "<a:ln w=\"12700\"><a:solidFill><a:srgbClr val=\"FF0000\"><a:alpha val=\"50000\"/></a:srgbClr></a:solidFill></a:ln></p:spPr>"
        + "<p:txBody><a:bodyPr/><a:p><a:r><a:rPr lang=\"en-US\" b=\"1\"/><a:t>text &amp; more</a:t></a:r></a:p></p:txBody></p:sp>"
        + "<p:sp><p:nvSpPr><p:cNvPr id=\"3\" name=\"U\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr/></p:sp></p:spTree></p:cSld></p:sld>";

    private const string Relationships =
        "<?xml version=\"1.0\"?><!-- c --><Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><?pi data?>"
        + "<Relationship Id=\"rId1\" Type=\"urn:t\" Target=\"slides/slide1.xml\"/><Relationship Id='rId2' Type=\"urn:t\" Target=\"a&amp;b\"><![CDATA[<x>]]></Relationship></Relationships>";

    private static byte[][] Seeds()
    {
        string latin1 = "<?xml version=\"1.0\" encoding=\"ISO-8859-1\"?><r a=\"\u00E9\"><s>\u00E9</s></r>";
        return
        [
            Encoding.UTF8.GetBytes(Slide),
            Encoding.UTF8.GetBytes(Relationships),
            Encoding.UTF8.GetBytes("<r><a x=\"1\"/><b>t</b><b>u</b></r>"),
            [0xFF, 0xFE, .. Encoding.Unicode.GetBytes("<?xml version=\"1.0\" encoding=\"UTF-16\"?><r><a/></r>")],
            Encoding.Latin1.GetBytes(latin1),
        ];
    }

    private static bool IsWellFormed(byte[] document)
    {
        return WellFormedError(document) is null;
    }

    private static string? WellFormedError(byte[] document)
    {
        var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Parse, XmlResolver = null, MaxCharactersFromEntities = 5_000_000, MaxCharactersInDocument = 20_000_000 };
        try
        {
            using var stream = new MemoryStream(document, writable: false);
            using var reader = XmlReader.Create(stream, settings);
            while (reader.Read())
            {
                // Read to the end: every token is checked.
            }

            return null;
        }
        catch (XmlException exception)
        {
            return exception.Message;
        }
    }

    private static byte[] Mutate(XmlMutator mutator, byte[] input, long seed, int steps = 1, int maxLength = MaxLength)
    {
        var context = new MutationContext(new FuzzRandom(seed), maxLength, []);
        byte[] current = input;
        for (int i = 0; i < steps; i++)
        {
            current = mutator.Mutate(current, context);
        }

        return current;
    }

    // ------------------------------------------------------------------ well-formedness

    [TestMethod]
    [Requirement("FR-TST-212")]
    public void Mutate_WellFormedPercentIs100_DocumentsStayWellFormed()
    {
        var mutator = new XmlMutator(wellFormedPercent: 100);
        int checkedDocuments = 0;

        foreach (byte[] seed in Seeds())
        {
            Assert.IsTrue(IsWellFormed(seed), "The seed must be well-formed.");
            for (long run = 0; run < 200; run++)
            {
                byte[] current = seed;
                var context = new MutationContext(new FuzzRandom(run), MaxLength, []);
                for (int step = 0; step < 4; step++)
                {
                    current = mutator.Mutate(current, context);
                    string? error = WellFormedError(current);
                    Assert.IsNull(error, $"Run {run} step {step}: {error} {Preview(current)}");
                    checkedDocuments++;
                }
            }
        }

        Assert.IsGreaterThan(3_000, checkedDocuments);
    }

    [TestMethod]
    [Requirement("FR-TST-212")]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    public void Mutate_WellFormedPercentIs0_MostDocumentsAreNotWellFormed()
    {
        var mutator = new XmlMutator(wellFormedPercent: 0);
        int rejected = 0;

        for (long run = 0; run < 1_000; run++)
        {
            byte[] output = Mutate(mutator, Seeds()[run % 3], run);
            if (!IsWellFormed(output))
            {
                rejected++;
            }
        }

        Assert.IsGreaterThan(800, rejected);
    }

    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    public void Mutate_WellFormedPercent_DecidesHowManyDocumentsStayWellFormed()
    {
        int fewer = Enumerable.Range(0, 500).Count(run => IsWellFormed(Mutate(new XmlMutator(10), Seeds()[run % 3], run)));
        int more = Enumerable.Range(0, 500).Count(run => IsWellFormed(Mutate(new XmlMutator(90), Seeds()[run % 3], run)));

        Assert.IsGreaterThan(fewer + 200, more);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new XmlMutator(-1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new XmlMutator(101));
    }

    // ------------------------------------------------------------------ what the mutator changes

    [TestMethod]
    [Requirement("FR-TST-212")]
    public void Mutate_AcrossManyRuns_ReachesEveryKindOfMutation()
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        byte[] seed = Encoding.UTF8.GetBytes(Slide);
        ElementFacts original = Facts(seed)!;
        foreach (int percent in new[] { 0, 100 })
        {
            var mutator = new XmlMutator(percent);
            for (long run = 0; run < 1_200; run++)
            {
                byte[] output = Mutate(mutator, seed, run, steps: 2);
                Observe(output, original, seen);
            }
        }

        string[] expected =
        [
            "element-deleted", "element-added", "elements-reordered", "boundary-coordinate-high", "boundary-coordinate-low", "boundary-line-width", "boundary-angle",
            "boundary-percentage", "attribute-added", "attribute-deleted", "prefix-renamed", "namespace-uri-changed", "mce-alternate-content", "mce-ignorable",
            "deep-nesting", "entity-declaration", "cdata", "comment", "processing-instruction", "utf-16", "iso-8859-1", "utf-8-bom", "truncated", "illegal-reference",
            "undeclared-prefix", "duplicate-attribute", "unquoted-attribute", "missing-end-tag", "mismatched-end-tag", "bad-declaration", "second-root", "text-changed",
        ];
        string[] missing = [.. expected.Where(feature => !seen.Contains(feature))];
        Assert.IsEmpty(missing, "Never produced: " + string.Join(", ", missing));
    }

    private sealed record ElementFacts(int Count, string[] Names, HashSet<string> Prefixes, HashSet<string> NamespaceUris, int MaxDepth, string[] Attributes, string[] Texts);

    private static ElementFacts? Facts(byte[] document)
    {
        var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Parse, XmlResolver = null, MaxCharactersFromEntities = 5_000_000, MaxCharactersInDocument = 20_000_000 };
        List<string> names = [];
        List<string> attributes = [];
        List<string> texts = [];
        HashSet<string> prefixes = new(StringComparer.Ordinal);
        HashSet<string> uris = new(StringComparer.Ordinal);
        int maxDepth = 0;
        try
        {
            using var stream = new MemoryStream(document, writable: false);
            using var reader = XmlReader.Create(stream, settings);
            while (reader.Read())
            {
                maxDepth = Math.Max(maxDepth, reader.Depth);
                if (reader.NodeType == XmlNodeType.Text)
                {
                    texts.Add(reader.Value);
                }

                if (reader.NodeType != XmlNodeType.Element)
                {
                    continue;
                }

                names.Add(reader.Name);
                _ = prefixes.Add(reader.Prefix);
                _ = uris.Add(reader.NamespaceURI);
                while (reader.MoveToNextAttribute())
                {
                    attributes.Add(reader.Name + "=" + reader.Value);
                }

                _ = reader.MoveToElement();
            }
        }
        catch (XmlException)
        {
            return null;
        }

        return new ElementFacts(names.Count, [.. names], prefixes, uris, maxDepth, [.. attributes], [.. texts]);
    }

    private static void Observe(byte[] output, ElementFacts original, HashSet<string> seen)
    {
        string text = output.Length >= 2 && output[0] is 0xFF or 0xFE ? Encoding.Unicode.GetString(output) : Encoding.Latin1.GetString(output);
        Note(output.Length >= 2 && output[0] == 0xFF && output[1] == 0xFE, "utf-16", seen);
        Note(output.Length >= 3 && output[0] == 0xEF && output[1] == 0xBB && output[2] == 0xBF, "utf-8-bom", seen);
        Note(text.Contains("ISO-8859-1", StringComparison.Ordinal), "iso-8859-1", seen);
        Note(text.Contains("<!ENTITY", StringComparison.Ordinal), "entity-declaration", seen);
        Note(text.Contains("<![CDATA[", StringComparison.Ordinal), "cdata", seen);
        Note(text.Contains("<!--", StringComparison.Ordinal), "comment", seen);
        Note(text.Contains("<?fz", StringComparison.Ordinal) || text.Contains("<?target", StringComparison.Ordinal) || text.Contains("<?xml-stylesheet", StringComparison.Ordinal), "processing-instruction", seen);
        Note(text.Contains("AlternateContent", StringComparison.Ordinal), "mce-alternate-content", seen);
        Note(text.Contains("mc:Ignorable", StringComparison.Ordinal) || text.Contains("mc:MustUnderstand", StringComparison.Ordinal), "mce-ignorable", seen);
        Note(text.Contains("27273042316901", StringComparison.Ordinal), "boundary-coordinate-high", seen);
        Note(text.Contains("-27273042329601", StringComparison.Ordinal), "boundary-coordinate-low", seen);
        Note(text.Contains("\"20116801\"", StringComparison.Ordinal), "boundary-line-width", seen);
        Note(text.Contains("\"21600000\"", StringComparison.Ordinal) || text.Contains("\"5400001\"", StringComparison.Ordinal), "boundary-angle", seen);
        Note(text.Contains("\"101%\"", StringComparison.Ordinal) || text.Contains("\"100001\"", StringComparison.Ordinal), "boundary-percentage", seen);
        Note(text.Contains("&#x110000;", StringComparison.Ordinal) || text.Contains("&undefined;", StringComparison.Ordinal) || text.Contains("&#xD800;", StringComparison.Ordinal), "illegal-reference", seen);
        Note(text.Contains(" a=1", StringComparison.Ordinal), "unquoted-attribute", seen);
        Note(text.Contains("<?xml version=\"1.1\"", StringComparison.Ordinal) || text.Contains("encoding=\"x-unknown\"", StringComparison.Ordinal) || text.Contains("standalone=\"maybe\"", StringComparison.Ordinal), "bad-declaration", seen);
        Note(text.Contains("</p:sld></p:sld>", StringComparison.Ordinal) is false && text.Split("<p:sld ").Length > 2, "second-root", seen);

        ElementFacts? facts = Facts(output);
        if (facts is null)
        {
            Note(!text.TrimEnd().EndsWith('>') || text.Length < 60, "truncated", seen);
            Note(text.Contains("<zz:", StringComparison.Ordinal), "undeclared-prefix", seen);
            Note(text.Contains(" a=\"1\" a=\"2\"", StringComparison.Ordinal) || text.Contains("a=\"1\" a=\"2\"", StringComparison.Ordinal), "duplicate-attribute", seen);
            Note(Regex_MissingEnd(text), "missing-end-tag", seen);
            Note(text.Contains("</x>", StringComparison.Ordinal) || text.Contains("</P:SLD>", StringComparison.Ordinal) || text.Contains("</p:cSld ", StringComparison.Ordinal) || text.Contains("</>", StringComparison.Ordinal), "mismatched-end-tag", seen);
            return;
        }

        Note(facts.Count < original.Count, "element-deleted", seen);
        Note(facts.Count > original.Count, "element-added", seen);
        Note(facts.Count == original.Count && !facts.Names.SequenceEqual(original.Names) && facts.Names.Order(StringComparer.Ordinal).SequenceEqual(original.Names.Order(StringComparer.Ordinal)), "elements-reordered", seen);
        Note(facts.Count == original.Count && facts.Attributes.Length > original.Attributes.Length, "attribute-added", seen);
        Note(facts.Count == original.Count && facts.Attributes.Length < original.Attributes.Length, "attribute-deleted", seen);
        Note(facts.Prefixes.Any(prefix => !original.Prefixes.Contains(prefix)) && facts.Count == original.Count, "prefix-renamed", seen);
        Note(facts.NamespaceUris.Any(uri => !original.NamespaceUris.Contains(uri)), "namespace-uri-changed", seen);
        Note(facts.MaxDepth > original.MaxDepth + 30, "deep-nesting", seen);
        Note(facts.Texts.Length > 0 && !facts.Texts.SequenceEqual(original.Texts), "text-changed", seen);
    }

    private static bool Regex_MissingEnd(string text)
    {
        // An element that opens and never closes: more start tags of p:spTree than end tags.
        return CountOf(text, "<p:spTree>") != CountOf(text, "</p:spTree>");
    }

    private static int CountOf(string text, string value)
    {
        int count = 0;
        int at = 0;
        while ((at = text.IndexOf(value, at, StringComparison.Ordinal)) >= 0)
        {
            count++;
            at += value.Length;
        }

        return count;
    }

    private static void Note(bool condition, string feature, HashSet<string> seen)
    {
        if (condition)
        {
            seen.Add(feature);
        }
    }

    private static string Preview(byte[] document)
    {
        string text = document.Length >= 2 && document[0] is 0xFF or 0xFE ? Encoding.Unicode.GetString(document) : Encoding.UTF8.GetString(document);
        return text.Length <= 600 ? text : text[..600] + "...";
    }

    [TestMethod]
    [Requirement("FR-TST-212")]
    public void Mutate_ChangesMostOfTheTime()
    {
        var mutator = new XmlMutator();
        byte[] seed = Encoding.UTF8.GetBytes(Slide);

        int changed = Enumerable.Range(0, 300).Count(run => !Mutate(mutator, seed, run).AsSpan().SequenceEqual(seed));

        Assert.IsGreaterThan(270, changed);
    }

    [TestMethod]
    [Requirement("FR-TST-212")]
    public void Mutate_InputWithoutAnElement_StartsFromADocument()
    {
        var mutator = new XmlMutator(wellFormedPercent: 100);

        foreach (byte[] input in new byte[][] { [], "plain text"u8.ToArray(), [0xFF, 0x00, 0x80] })
        {
            Assert.IsTrue(IsWellFormed(Mutate(mutator, input, 3)));
        }
    }

    [TestMethod]
    [Requirement("FR-TST-212")]
    public void Mutate_Encodings_AreKeptByTheOperationsThatDoNotChangeThem()
    {
        var mutator = new XmlMutator(wellFormedPercent: 100);
        byte[] utf16 = Seeds()[3];
        int kept = 0;

        for (long run = 0; run < 100; run++)
        {
            byte[] output = Mutate(mutator, utf16, run);
            if (output.Length >= 2 && output[0] == 0xFF && output[1] == 0xFE)
            {
                kept++;
            }
        }

        Assert.IsGreaterThan(50, kept, "Most operations leave the encoding alone.");
    }

    [TestMethod]
    public void Mutate_RespectsTheLengthLimit()
    {
        foreach (int limit in new[] { 50, 300, 2_000 })
        {
            foreach (int percent in new[] { 0, 100 })
            {
                var mutator = new XmlMutator(percent);
                for (long run = 0; run < 300; run++)
                {
                    byte[] output = Mutate(mutator, Encoding.UTF8.GetBytes(Relationships)[..Math.Min(limit, Relationships.Length)], run, steps: 2, maxLength: limit);

                    Assert.IsLessThanOrEqualTo(limit, output.Length, $"Limit {limit}, percent {percent}, run {run}.");
                }
            }
        }
    }

    [TestMethod]
    [Requirement("FR-TST-212")]
    [TestCategory(TestCategories.Determinism)]
    public void Mutate_SameGeneratorState_GivesTheSameBytes()
    {
        foreach (byte[] seed in Seeds())
        {
            for (long run = 0; run < 100; run++)
            {
                CollectionAssert.AreEqual(Mutate(new XmlMutator(), seed, run, steps: 3), Mutate(new XmlMutator(), seed, run, steps: 3), $"Run {run}.");
            }
        }
    }

    [TestMethod]
    public void Mutate_DoesNotChangeItsInput()
    {
        byte[] seed = Encoding.UTF8.GetBytes(Slide);
        byte[] copy = [.. seed];

        _ = Mutate(new XmlMutator(), seed, 3, steps: 10);

        CollectionAssert.AreEqual(copy, seed);
    }

    [TestMethod]
    public void Mutate_DeeplyNestedInput_DoesNotOverflowTheStack()
    {
        string deep = string.Concat(Enumerable.Repeat("<a b=\"1\">", 3_000)) + "x" + string.Concat(Enumerable.Repeat("</a>", 3_000));
        byte[] input = Encoding.UTF8.GetBytes(deep);

        foreach (int percent in new[] { 0, 100 })
        {
            for (long run = 0; run < 8; run++)
            {
                byte[] output = Mutate(new XmlMutator(percent), input, run, steps: 2, maxLength: 1 << 20);

                Assert.IsLessThanOrEqualTo(1 << 20, output.Length);
            }
        }
    }

    [TestMethod]
    public void Mutator_Describes_ItselfToTheEngine()
    {
        var mutator = new XmlMutator();

        Assert.AreEqual(MutatorKind.Structure, mutator.Kind);
        Assert.IsTrue(mutator.AppliesTo(FuzzInputFormat.Xml));
        Assert.IsFalse(mutator.AppliesTo(FuzzInputFormat.Zip));
        Assert.IsFalse(string.IsNullOrWhiteSpace(mutator.Name));
    }

    // ------------------------------------------------------------------ finding planted bugs

    [TestMethod]
    [Requirement("TR-TST-004")]
    [DataRow("CoordinateBeyondInt32")]
    [DataRow("DeepNesting")]
    [DataRow("McePrefixUndeclared")]
    [DataRow("ByteOrderMark")]
    [DataRow("NestedSameName")]
    [DataRow("WideSiblings")]
    public void Engine_WithTheXmlMutator_FindsThePlantedXmlBug(string name)
    {
        PlantedXmlBug bug = Enum.Parse<PlantedXmlBug>(name);
        var target = new PlantedXmlBugTarget(bug, MutatorSeeds.Xml(Slide, Relationships, "<r><a x=\"1\"/><b>t</b></r>"));
        var options = new FuzzCampaignOptions
        {
            Seed = 5,
            MaxInputs = 40_000,
            MaxDuration = Timeout.InfiniteTimeSpan,
            MaxFindings = 1,
            MaxInputLength = 16_384,
            Mutators = [new XmlMutator(), .. ByteMutators.All],
        };

        FuzzCampaignResult result = new Engine().Run(target, options);

        Assert.HasCount(1, result.Findings, $"The planted bug {bug} was not found in {result.Executions} inputs.");
        Assert.AreEqual(FindingKind.UnexpectedException, result.Findings[0].Kind);
        StringAssert.Contains(result.Findings[0].Message, bug.ToString());
        Assert.IsLessThan(20_000L, result.Executions, "The bug should be found well within the budget.");
    }
    [TestMethod]
    [Requirement("TR-TST-004")]
    public void Engine_WithoutTheXmlMutator_DoesNotReachTheStructuralBugs()
    {
        // A byte mutator does not wrap an element in an mc:Choice whose Requires names an undeclared prefix.
        var target = new PlantedXmlBugTarget(PlantedXmlBug.McePrefixUndeclared, MutatorSeeds.Xml(Slide));
        var options = new FuzzCampaignOptions { Seed = 5, MaxInputs = 5_000, MaxDuration = Timeout.InfiniteTimeSpan, MaxFindings = 1, MaxInputLength = 16_384, Mutators = [.. ByteMutators.All] };

        FuzzCampaignResult result = new Engine().Run(target, options);

        Assert.IsEmpty(result.Findings);
    }
}

// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Conformance.Pptx;
using PowerSharp.Conformance.RoundTrip;
using PowerSharp.Conversion;
using PowerSharp.RichText;
using PowerSharp.Testing;
using PowerSharp.Testing.Conformance;
using CorpusApi = PowerSharp.Testing.Corpus.Corpus;
using CorpusFile = PowerSharp.Testing.Corpus.CorpusFile;

namespace PowerSharp.Conformance.Conversion;

/// <summary>
/// The acceptance of merges (T34.12.03, TR-LOW-003): each formatting mode with sources of other slide sizes, with and without a section for each source. The results are valid against the schemas and have
/// the slides, sections, notes and comments of the sources when they are read again. PowerPoint opens them where it is installed; <c>docs/testing/manual/merge.md</c> has the record.
/// </summary>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("TR-LOW-003")]
public sealed class MergeAcceptanceTests
{
    // Decks of 4:3 and 16:9 with sections, comments, a diagram, an embedded object, a chart and pictures.
    private static readonly string[] s_files = ["slide-size-screen4x3", "comments-threaded-legacy", "smartart-row", "ole-embedded", "conformance-text-transitional", "table-row-growth"];
    private static readonly bool[] s_choices = [false, true];

    /// <summary>Gets or sets the context.</summary>
    public TestContext TestContext { get; set; } = null!;

    /// <summary>Gets the kinds of merges.</summary>
    public static IEnumerable<(MergeFormatting Formatting, SlideSizeScaling Scaling, bool Sections)> Merges =>
        from formatting in Enum.GetValues<MergeFormatting>()
        from scaling in Enum.GetValues<SlideSizeScaling>()
        from sections in s_choices
        select (formatting, scaling, sections);

    /// <summary>Gets the files of the corpus that hold a presentation in a package.</summary>
    public static IEnumerable<string> Files => CorpusApi.Default.Files.Where(static file => file is { IsCached: true, OpensWithoutRepair: true } && file.Format is "pptx" or "pptm" or "ppsx" or "potx").Select(static file => file.Id);

    [TestMethod]
    [DynamicData(nameof(Merges))]
    [Timeout(TestTimeouts.Slow, CooperativeCancellation = true)]
    public void Merge_IsValid_AndHasWhatTheSourcesHave(MergeFormatting formatting, SlideSizeScaling scaling, bool sections)
    {
        _ = SchemaAssert.RequireSchemas();
        using var folder = new TestTempDirectory();
        (List<string> paths, HashSet<string> known) = Sources(folder.Path);
        string template = Path.Combine(folder.Path, "template.potx");
        using (var deck = Presentation.Create())
        {
            deck.SetSlideSize(SlideSize.FromPreset(SlideSizePreset.Screen16x10));
            deck.Save(template);
        }

        string output = Path.Combine(folder.Path, "merged.pptx");
        var options = new MergeOptions { Formatting = formatting, Scaling = scaling, SectionPerSource = sections, TemplatePath = formatting == MergeFormatting.UseTemplate ? template : null };

        MergeResult result = PresentationMerger.Merge(paths, output, options, TestContext.CancellationToken);

        byte[] content = File.ReadAllBytes(output);
        string[] faults = Findings(content, known);
        Assert.IsEmpty(faults, string.Join('\n', faults));
        using var merged = Presentation.Load(content);
        Presentation[] sources = [.. paths.Select(static path => Presentation.Load(path))];
        try
        {
            Slide[] expected = [.. sources.SelectMany(static source => source.Slides)];
            Assert.HasCount(expected.Length, merged.Slides);
            Assert.AreEqual(expected.Length, result.Sources.Sum(static source => source.SlideCount));
            using var first = Presentation.Load(formatting == MergeFormatting.UseTemplate ? template : paths[0]);
            Assert.AreEqual(first.SlideSize.Width, merged.SlideSize.Width);
            Assert.AreEqual(first.SlideSize.Height, merged.SlideSize.Height);
            for (int i = 0; i < expected.Length; i++)
            {
                Assert.AreEqual(expected[i].Hidden, merged.Slides[i].Hidden, $"slide {i + 1}");
                Assert.AreEqual(expected[i].Comments.Count, merged.Slides[i].Comments.Count, $"slide {i + 1}");
                Assert.AreEqual(expected[i].Notes?.Text ?? string.Empty, merged.Slides[i].Notes?.Text ?? string.Empty, $"slide {i + 1}");
            }

            string[] texts = [.. sources.SelectMany(static source => Texts(source))];
            CollectionAssert.AreEqual(texts, Texts(merged));
            Assert.AreEqual(string.Join('|', SectionsOf(paths, sources, sections)), string.Join('|', merged.Sections.Select(static section => section.Name)));
        }
        finally
        {
            Array.ForEach(sources, static source => source.Dispose());
        }
    }

    [TestMethod]
    [DynamicData(nameof(Files))]
    [Timeout(TestTimeouts.Slow, CooperativeCancellation = true)]
    public void DeckOfTheCorpus_MergesWithoutANewFault(string id)
    {
        _ = SchemaAssert.RequireSchemas();
        CorpusFile file = CorpusApi.Default.Get(id);
        byte[] content = file.ReadAllBytes();
        using Presentation deck = ConversionDecks.Build();
        HashSet<string> known = [.. Keys(content), .. Keys(ConversionDecks.Save(deck, DocumentFormat.Pptx))];
        using var source = Presentation.Load(content);
        SetNumbers(source, deck.FirstSlideNumber + deck.Slides.Count);
        foreach (MergeFormatting formatting in new[] { MergeFormatting.KeepSourceFormatting, MergeFormatting.UseFirstDesign })
        {
            using var output = new MemoryStream();

            _ = PresentationMerger.Merge([new MergeSource(Presentation: deck), new MergeSource(Stream: new MemoryStream(content, writable: false))], output, new MergeOptions { Formatting = formatting }, TestContext.CancellationToken);

            byte[] merged = output.ToArray();
            string[] faults = Findings(merged, known);
            Assert.IsEmpty(faults, formatting + ": " + string.Join('\n', faults));
            using var again = Presentation.Load(merged);
            Assert.HasCount(deck.Slides.Count + source.Slides.Count, again.Slides);
            CollectionAssert.AreEqual(Texts(source), Texts(again)[deck.Slides.Count..], formatting.ToString());
        }
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow, CooperativeCancellation = true)]
    public void EveryMerge_OpensInPowerPoint()
    {
        if (Environment.GetEnvironmentVariable(PowerPointOpenCheck.CommandVariable) is not { Length: > 0 } tool)
        {
            Assert.Inconclusive($"Set {PowerPointOpenCheck.CommandVariable} to powersharp-reference-render.dll on a computer with PowerPoint (the nightly workflow does on the reference runner).");
            return;
        }

        using var folder = new TestTempDirectory();
        List<string> paths = Sources(folder.Path).Paths;
        List<RoundTripOutput> outputs = [];
        foreach ((MergeFormatting formatting, SlideSizeScaling scaling, bool sections) in Merges)
        {
            using var output = new MemoryStream();
            _ = PresentationMerger.Merge(
                [.. paths.Select(static path => new MergeSource(path))], output,
                new MergeOptions { Formatting = formatting, Scaling = scaling, SectionPerSource = sections, TemplatePath = formatting == MergeFormatting.UseTemplate ? paths[0] : null }, TestContext.CancellationToken);
            using var merged = Presentation.Load(output.ToArray());
            outputs.Add(new RoundTripOutput($"merge-{formatting}-{scaling}-{sections}", "pptx", output.ToArray(), merged.Slides.Count));
        }

        string checks = Path.Combine(folder.Path, "check");
        _ = PowerPointOpenCheck.Write(outputs, checks);

        RoundTripReport report = PowerPointOpenCheck.Judge(PowerPointOpenCheck.Run(tool, CorpusApi.Default.RepositoryRoot, checks));

        TestContext.WriteLine(report.ToString());
        Assert.IsTrue(report.Results.All(static result => result.Outcome == RoundTripOutcome.Passed), report.ToString());
    }

    // The built deck comes first; its size is 16:9. Files of the corpus that are not in the cache are left out.
    private static (List<string> Paths, HashSet<string> Known) Sources(string folder)
    {
        var paths = new List<string>();
        var known = new HashSet<string>();
        using (Presentation deck = ConversionDecks.Build())
        {
            Add("built", ConversionDecks.Save(deck, DocumentFormat.Pptx));
        }

        foreach (string name in s_files)
        {
            CorpusFile file = CorpusApi.Default.Get("team-authored/" + name);
            if (file.IsCached)
            {
                Add(name, file.ReadAllBytes());
            }
        }

        return (paths, known);

        void Add(string name, byte[] content)
        {
            paths.Add(Path.Combine(folder, name + ".pptx"));
            File.WriteAllBytes(paths[^1], content);
            known.UnionWith(Keys(content));
        }
    }

    // A slide has another part name in the merged deck, so an error that a source has already is known by its element and its message (FR-TST-194).
    private static string[] Findings(byte[] content, HashSet<string> known)
    {
        return [.. OutputValidators.PackageFindings(content).Where(finding => !known.Contains(KeyOf(finding))).Select(static finding => finding.ToString())];
    }

    private static IEnumerable<string> Keys(byte[] content)
    {
        return OutputValidators.PackageFindings(content).Select(KeyOf);
    }

    private static string KeyOf(SchemaFinding finding)
    {
        return finding.Path[(finding.Path.LastIndexOf('/') + 1)..].Split('[')[0] + " " + SchemaFindingKey.Of(finding).Message;
    }

    // The slides of neighbours without sections are together in one with the default name (MergeOptions.SectionPerSource).
    private static List<string> SectionsOf(List<string> paths, Presentation[] sources, bool sectionPerSource)
    {
        if (sectionPerSource)
        {
            return [.. paths.Select(static path => Path.GetFileNameWithoutExtension(path))];
        }

        var names = new List<string>();
        bool isDefault = false;
        foreach (Presentation source in sources)
        {
            if (source.Sections.Count > 0)
            {
                names.AddRange(source.Sections.Select(static section => section.Name));
            }
            else if (!isDefault)
            {
                names.Add("Default Section");
            }

            isDefault = source.Sections.Count == 0;
        }

        return names;
    }

    // A slide-number field shows the place of its slide in the merged deck.
    private static void SetNumbers(Presentation source, int first)
    {
        foreach (Slide slide in source.Slides)
        {
            foreach (TextField field in slide.GetTextBodies().SelectMany(static body => body.Paragraphs).SelectMany(static paragraph => paragraph.Items).OfType<TextField>().Where(static field => field.Type == FieldType.SlideNumber))
            {
                field.CachedText = (first + slide.Index).ToString(CultureInfo.InvariantCulture);
            }
        }
    }

    private static string[] Texts(Presentation presentation)
    {
        return [.. PresentationText.Extract(presentation, new TextExtractionOptions(IncludeMasterText: false, IncludeLayoutText: false)).Slides.Select(static slide => slide.Text)];
    }
}

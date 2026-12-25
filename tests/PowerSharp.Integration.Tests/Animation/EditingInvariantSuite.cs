// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using PowerSharp.Animation;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Testing.Conformance;
using PowerSharp.Testing.Corpus;

namespace PowerSharp.Integration.Tests.Animation;

/// <summary>
/// Edits of the decks of the animation corpus leave a timing that fits its slide (T20.27.06, TR-ANI-014, FR-ANI-250 to FR-ANI-256): no effect and no build names a shape or a paragraph that is gone, the IDs of the nodes are unique, and
/// the saved deck is valid and comes back with the same effects.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Integration)]
[Requirement("TR-ANI-014")]
public sealed partial class EditingInvariantSuite
{
    private static readonly XNamespace s_p = "http://schemas.openxmlformats.org/presentationml/2006/main";

    public static IEnumerable<string> Decks()
    {
        return ["animations-sequences", "animations-structures", "animations-paragraphs", "animations-chart-builds", "animations-shape-edits", "animations-builds", "animations-playback"];
    }

    [TestMethod]
    [DynamicData(nameof(Decks))]
    [Timeout(120_000, CooperativeCancellation = true)]
    [Requirement("FR-ANI-250")]
    public void DeletingAShape(string name)
    {
        using Presentation deck = Load(name);
        int removed = 0;
        foreach (Slide slide in deck.Slides)
        {
            if (Animated(slide).FirstOrDefault() is { } shape)
            {
                uint id = shape.Id;
                Assert.IsTrue(slide.Shapes.Shapes.Remove(shape));
                Assert.DoesNotContain(id, TargetsOf(slide), slide.Name);
                removed++;
            }
        }

        Assert.IsGreaterThan(0, removed);
        Check(deck);
    }

    [TestMethod]
    [DynamicData(nameof(Decks))]
    [Timeout(120_000, CooperativeCancellation = true)]
    [Requirement("FR-ANI-251")]
    public void CloningASlide(string name)
    {
        using Presentation deck = Load(name);
        foreach (Slide slide in deck.Slides.ToArray())
        {
            Slide copy = deck.Slides.AddClone(slide);
            Assert.AreEqual(Describe(slide), Describe(copy), slide.Name);
        }

        Check(deck);
    }

    [TestMethod]
    [DynamicData(nameof(Decks))]
    [Timeout(120_000, CooperativeCancellation = true)]
    [Requirement("FR-ANI-251")]
    public void ImportingIntoAnotherPresentation(string name)
    {
        using Presentation deck = Load(name);
        using var target = Presentation.Create();
        _ = target.Importer.ImportSlides(deck, [.. deck.Slides], 0);

        Assert.HasCount(deck.Slides.Count, target.Slides);
        for (int i = 0; i < deck.Slides.Count; i++)
        {
            Assert.AreEqual(Describe(deck.Slides[i]), Describe(target.Slides[i]), deck.Slides[i].Name);
        }

        Check(target);
    }

    [TestMethod]
    [DynamicData(nameof(Decks))]
    [Timeout(120_000, CooperativeCancellation = true)]
    [Requirement("FR-ANI-254")]
    public void GroupingShapes(string name)
    {
        using Presentation deck = Load(name);
        int grouped = 0;
        foreach (Slide slide in deck.Slides)
        {
            Shape[] shapes = [.. slide.Shapes.Shapes.Where(static shape => shape is AutoShape && shape.Placeholder is null).Take(2)];
            if (shapes.Length == 2)
            {
                _ = slide.Shapes.Group(shapes);
                foreach (Shape shape in shapes)
                {
                    Assert.DoesNotContain(shape.Id, TargetsOf(slide), slide.Name);
                }

                grouped++;
            }
        }

        if (grouped == 0)
        {
            // The slides of this deck have one shape each.
            return;
        }

        Check(deck);
    }

    [TestMethod]
    [DynamicData(nameof(Decks))]
    [Timeout(120_000, CooperativeCancellation = true)]
    public void DeletingTheFirstParagraph(string name)
    {
        using Presentation deck = Load(name);
        foreach (Slide slide in deck.Slides)
        {
            foreach (TextBody body in slide.Shapes.Shapes.OfType<AutoShape>().Select(static shape => shape.TextBody).OfType<TextBody>().Where(static body => body.Paragraphs.Count > 1))
            {
                body.RemoveParagraphAt(0);
            }
        }

        Check(deck);
    }

    [TestMethod]
    [DynamicData(nameof(Decks))]
    [Timeout(120_000, CooperativeCancellation = true)]
    [Requirement("FR-ANI-253")]
    public void RepairingDuplicateShapeIds(string name)
    {
        using var deck = Presentation.Load(DuplicateIds(Read(name)));
        foreach (Slide slide in deck.Slides)
        {
            uint[] ids = [.. slide.Shapes.Descendants().Select(static item => item.Id)];
            Assert.HasCount(ids.Length, ids.Distinct(), slide.Name);

            // A slide that nobody edits is written as it was read, with its duplicates.
            if (slide.Shapes.Descendants().FirstOrDefault() is { } shape)
            {
                shape.Name += " edited";
            }
        }

        Check(deck);
    }

    private static void Check(Presentation deck)
    {
        string[] expected = [.. deck.Slides.Select(Describe)];
        using var stream = new MemoryStream();
        deck.Save(stream, DocumentFormat.Pptx);
        byte[] package = stream.ToArray();
        CheckMarkup(package);
        using (var again = Presentation.Load(package))
        {
            Assert.AreSequenceEqual(expected, [.. again.Slides.Select(Describe)]);
            foreach (Slide slide in again.Slides)
            {
                // A timing that names what is not there would fail here or draw nothing.
                _ = SlideTimeline.Compile(slide).GetStepStates();
            }
        }

        CheckDecks.AssertValid(package);
    }

    private static void CheckMarkup(byte[] package)
    {
        using var zip = new ZipArchive(new MemoryStream(package, writable: false));
        foreach (ZipArchiveEntry entry in zip.Entries.Where(static entry => entry.FullName.StartsWith("ppt/slides/slide", StringComparison.Ordinal)))
        {
            using Stream part = entry.Open();
            XElement slide = XDocument.Load(part).Root!;
            if (slide.Descendants(s_p + "timing").FirstOrDefault() is not { } timing)
            {
                continue;
            }

            string[] nodes = [.. timing.Descendants(s_p + "cTn").Attributes("id").Select(static id => id.Value)];
            Assert.HasCount(nodes.Length, nodes.Distinct(), entry.FullName);
            var shapes = slide.Descendants(s_p + "cNvPr").ToDictionary(static shape => shape.Attribute("id")!.Value, StringComparer.Ordinal);
            foreach (XAttribute shape in timing.Descendants().Attributes("spid"))
            {
                Assert.IsTrue(shapes.ContainsKey(shape.Value), entry.FullName + ": " + shape.Parent!.Name.LocalName + " " + shape);
            }

            foreach (XElement range in timing.Descendants(s_p + "pRg"))
            {
                string id = range.Ancestors(s_p + "spTgt").First().Attribute("spid")!.Value;
                int count = shapes[id].Ancestors(s_p + "sp").First().Elements(s_p + "txBody").Elements().Count(static element => element.Name.LocalName == "p");
                Assert.IsLessThan(count, int.Parse(range.Attribute("end")!.Value, CultureInfo.InvariantCulture), entry.FullName + ": " + range);
            }
        }
    }

    private static IEnumerable<Shape> Animated(Slide slide)
    {
        uint[] ids = TargetsOf(slide);
        return slide.Shapes.Shapes.Where(shape => ids.Contains(shape.Id));
    }

    private static uint[] TargetsOf(Slide slide)
    {
        return [.. EffectsOf(slide).Select(static effect => (effect.Target as ShapeTarget)?.ShapeId).OfType<uint>(), .. (slide.Timing?.Builds.Select(static build => build.ShapeId) ?? [])];
    }

    private static IEnumerable<AnimationEffect> EffectsOf(Slide slide)
    {
        return slide.Timing is { } timing ? timing.MainSequence.Effects.Concat(timing.InteractiveSequences.SelectMany(static sequence => sequence.Effects)) : [];
    }

    private static string Describe(Slide slide)
    {
        var text = new StringBuilder();
        foreach (AnimationEffect effect in EffectsOf(slide))
        {
            Shape? target = effect.Target is ShapeTarget shape ? slide.Shapes.FindById(shape.ShapeId) : null;
            _ = text.Append(CultureInfo.InvariantCulture, $"{effect.Preset} {effect.Trigger} {effect.Timing.Delay} {effect.Timing.Duration} {target?.Name}\n");
        }

        foreach (BuildEntry build in slide.Timing?.Builds ?? Enumerable.Empty<BuildEntry>())
        {
            _ = text.Append(CultureInfo.InvariantCulture, $"{build.GetType().Name} {build.GroupId} {slide.Shapes.FindById(build.ShapeId)?.Name}\n");
        }

        return text.ToString();
    }

    private static Presentation Load(string name)
    {
        return Presentation.Load(Read(name));
    }

    private static byte[] Read(string name)
    {
        CorpusFile file = Corpus.Default.Get("team-authored/" + name);
        if (!file.IsCached)
        {
            Assert.Inconclusive(file.Id + " is not in the cache; run: " + Corpus.FetchCommand);
        }

        return file.ReadAllBytes();
    }

    // Gives the last shape of each slide that the timing does not name the ID of the first one. The effects of the first shape are then those of two.
    private static byte[] DuplicateIds(byte[] package)
    {
        using var stream = new MemoryStream();
        stream.Write(package);
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Update, leaveOpen: true))
        {
            foreach (string name in zip.Entries.Select(static entry => entry.FullName).Where(static name => name.StartsWith("ppt/slides/slide", StringComparison.Ordinal)).ToArray())
            {
                string xml;
                using (var reader = new StreamReader(zip.GetEntry(name)!.Open()))
                {
                    xml = reader.ReadToEnd();
                }

                // The first match is the shape tree itself.
                MatchCollection ids = ShapeId().Matches(xml);
                if (ids.Skip(2).LastOrDefault(id => !xml.Contains($"spid=\"{id.Groups[1].Value}\"", StringComparison.Ordinal))?.Groups[1] is { } last)
                {
                    xml = xml.Remove(last.Index, last.Length).Insert(last.Index, ids[1].Groups[1].Value);
                    zip.GetEntry(name)!.Delete();
                    using var writer = new StreamWriter(zip.CreateEntry(name).Open(), new UTF8Encoding(false));
                    writer.Write(xml);
                }
            }
        }

        return stream.ToArray();
    }

    [GeneratedRegex("<p:cNvPr id=\"([0-9]+)\"", RegexOptions.CultureInvariant)]
    private static partial Regex ShapeId();
}

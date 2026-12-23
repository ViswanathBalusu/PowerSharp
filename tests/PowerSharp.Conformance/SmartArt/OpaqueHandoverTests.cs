// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Conformance.DocumentModel;
using PowerSharp.Primitives.Limits;
using PowerSharp.Shapes;
using PowerSharp.SmartArt;
using PowerSharp.Testing;
using PowerSharp.Testing.Corpus;
using CorpusApi = PowerSharp.Testing.Corpus.Corpus;

namespace PowerSharp.Conformance.SmartArt;

/// <summary>
/// A diagram that is read as SmartArt is saved like one that is kept as an unknown graphic frame (T18.01.01). The second read uses a limit that every diagram
/// breaks, which gives the unknown frame.
/// </summary>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("FR-SMA-001")]
[Requirement("FR-SMA-008")]
public sealed class OpaqueHandoverTests
{
    [TestMethod]
    [Timeout(TestTimeouts.Slow)] // It loads and saves every cached deck of the corpus that holds a diagram, twice.
    public void UneditedDiagrams_AreSavedLikeUnknownFrames()
    {
        CorpusFile[] decks = [.. CorpusApi.Query("format:pptx and part:/ppt/diagrams/data#.xml").Where(static file => file.IsCached)];
        if (decks.Length == 0)
        {
            Assert.Inconclusive("The corpus holds no deck with a diagram (not added to the manifests, or corpus fetch has not run).");
        }

        var different = new List<string>();
        int diagrams = 0;
        foreach (CorpusFile deck in decks)
        {
            byte[] package = deck.ReadAllBytes();
            using Presentation typed = FixtureRoundTrip.Load(package);
            using var opaque = Presentation.Load(
                new MemoryStream(package, writable: false),
                new LoadOptions { Format = DocumentFormat.Pptx, Limits = ResourceLimits.Server with { SmartArtMaxPoints = 1 } });
            int read = Count<SmartArtFrame>(typed);
            diagrams += read;
            Assert.AreEqual((0, true), (Count<SmartArtFrame>(opaque), Count<UnknownGraphicFrame>(opaque) >= read), deck.Id);
            if (!FixtureRoundTrip.Save(typed).AsSpan().SequenceEqual(FixtureRoundTrip.Save(opaque)))
            {
                different.Add(deck.Id);
            }
        }

        Assert.IsEmpty(different, string.Join(", ", different));
        Assert.IsGreaterThan(0, diagrams);
    }

    private static int Count<T>(Presentation presentation)
        where T : Shape
    {
        return presentation.Slides.Sum(static slide => Count<T>(slide.Shapes.Shapes));
    }

    private static int Count<T>(IEnumerable<Shape> shapes)
        where T : Shape
    {
        return shapes.Sum(static shape => shape switch { T => 1, GroupShape group => Count<T>(group.Shapes), _ => 0 });
    }
}

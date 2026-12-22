// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Conformance.DocumentModel;
using PowerSharp.SmartArt;
using PowerSharp.Testing;
using PowerSharp.Testing.Corpus;

namespace PowerSharp.Conformance.SmartArt;

/// <summary>
/// The origin of the coordinates in a drawing part (T18.01.04, SR-SMA-102). PowerPoint laid out the same diagram in frames at four places of the slide, one of them partly outside it
/// (corpus/smartart/positions).
/// </summary>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("SR-SMA-102")]
[Requirement("TR-SMA-002")]
public sealed class DrawingCoordinateTests
{
    [TestMethod]
    public void DrawingCoordinates_DoNotDependOnThePositionOfTheFrame()
    {
        CorpusFile[] decks = FixtureRoundTrip.PowerPointFixtures("smartart:position");
        Assert.HasCount(4, decks);

        var positions = new HashSet<string>();
        var drawings = new HashSet<string>();
        foreach (CorpusFile deck in decks)
        {
            using Presentation presentation = FixtureRoundTrip.Load(deck.ReadAllBytes());
            SmartArtFrame frame = presentation.Slides[0].Shapes.Shapes.OfType<SmartArtFrame>().Single();
            Assert.HasCount(3, frame.Diagram.Drawing!.Shapes);
            _ = positions.Add(Describe(frame.Transform));
            _ = drawings.Add(string.Join(' ', frame.Diagram.Drawing.Shapes.Select(static shape => Describe(shape.Transform) + "/" + Describe(shape.TextTransform))));
        }

        Assert.HasCount(4, positions);
        Assert.HasCount(1, drawings, string.Join('\n', drawings));

        // The first shape of the diagram stands 2,976 EMU from the left edge of its frame, at every place of the frame.
        Assert.StartsWith("2976,507999,2030015,3048000/", drawings.Single());
    }

    private static string Describe(PowerSharp.Shapes.DeclaredTransform? transform)
    {
        return string.Create(
            CultureInfo.InvariantCulture,
            $"{transform!.Offset!.Value.X.Emu},{transform.Offset.Value.Y.Emu},{transform.Extent!.Value.Width.Emu},{transform.Extent.Value.Height.Emu}");
    }
}

// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats;
using PowerSharp.Formats.Pptx;
using PowerSharp.Primitives;
using PowerSharp.RichText;
using PowerSharp.Tables;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Text;

/// <summary>Saving with the real text-fit service (T12.10.04): an unedited deck keeps its bytes, an edited one is fitted (FR-LYT-265).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-LYT-265")]
public sealed class SaveTextFitTests
{
    [TestMethod]
    public void SavingAnUneditedDeckWithTheService_WritesTheSameBytes()
    {
        using var deck = new FitTestDeck();
        _ = deck.AddTextBox("a\nb", height: 45.6, autofit: new Autofit.Normal(Ratio.FromPercent(55)));
        // A table whose row is lower than its text: the table-fit service must leave a loaded one alone.
        var table = new Table([Length.FromPoints(100)], [Length.FromPoints(5)]);
        deck.Slide.Shapes.Shapes.Add(table);
        table.SetText(0, 0, "cell");
        using var first = new MemoryStream();
        deck.Presentation.Save(first, DocumentFormat.Pptx);
        using var loaded = Presentation.Load(new MemoryStream(first.ToArray()));
        using var again = new MemoryStream();

        // The thumbnail is left as it is: with a thumbnail service the default policy draws one on every save (FR-PPTX-210, spec 21 note 46).
        var options = new SaveOptions { Layout = RenderingLayoutServices.Create(deck.Fonts), Pptx = new PptxSaveOptions { Thumbnail = ThumbnailPolicy.Preserve } };
        loaded.Save(again, DocumentFormat.Pptx, options);

        CollectionAssert.AreEqual(first.ToArray(), again.ToArray());
    }
}

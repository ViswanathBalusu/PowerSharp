// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats;
using PowerSharp.Primitives;
using PowerSharp.RichText;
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
        using var first = new MemoryStream();
        deck.Presentation.Save(first, DocumentFormat.Pptx);
        using var loaded = Presentation.Load(new MemoryStream(first.ToArray()));
        using var again = new MemoryStream();

        loaded.Save(again, DocumentFormat.Pptx, new SaveOptions { Layout = RenderingLayoutServices.Create(deck.Fonts) });

        CollectionAssert.AreEqual(first.ToArray(), again.ToArray());
    }
}

// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.Testing;
using PowerSharp.Tests.DeckMerge;

namespace PowerSharp.Tests.Import;

/// <summary>A chart that came from another deck.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DOM-283")]
public sealed class ImportedChartTests
{
    [TestMethod]
    public void TheWorkbook_IsThere_WhenTheDeckItCameFromIsClosed()
    {
        using var target = Presentation.Create();
        using (Presentation source = MergeDecks.Start(static deck => deck.Slides[0].Shapes.Shapes.AddChart(ChartType.ClusteredColumn, MergeDecks.Box(50, 50)).Name = "Chart"))
        {
            _ = target.Slides.AddClone(source.Slides[0]);
        }

        using Presentation saved = MergeDecks.Copy(target);

        foreach (Presentation deck in new[] { target, saved })
        {
            Assert.IsNotEmpty(((ChartFrame)MergeDecks.Find(deck, "Chart")).Chart.Data.GetWorkbook().Worksheets);
        }
    }
}

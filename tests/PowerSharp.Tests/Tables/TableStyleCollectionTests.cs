// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.AgentInterface.History;
using PowerSharp.Formatting;
using PowerSharp.Tables;
using PowerSharp.Testing;
using static PowerSharp.Tests.Agent.Refs.RefFixtures;
using static PowerSharp.Tests.Tables.TableEditFixtures;

namespace PowerSharp.Tests.Tables;

/// <summary>The collection of table styles (FR-TBL-009, FR-TBL-065).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TBL-009")]
[Requirement("FR-TBL-065")]
public sealed class TableStyleCollectionTests
{
    private static readonly TableStylePart s_part = new(new TableCellTextStyle(OnOffStyle.On, null, null, null), null);

    [TestMethod]
    public void CustomStyles_AreFound_Copied_Edited_AndUndone()
    {
        using Presentation presentation = NewPresentation();
        TableStyleCollection styles = presentation.TableStyles;
        PresentationHistory history = presentation.EnableHistory(HistoryOptions.Default);

        TableStyle first = styles.AddCustom("First");
        first[TableRegion.FirstRow] = s_part;
        TableStyle copy = styles.AddCustom("Copy", first);
        copy[TableRegion.LastRow] = s_part;

        Assert.AreSame(copy, styles.Find(copy.StyleId));
        Assert.IsNull(styles.Find(Guid.Empty));
        Assert.AreEqual(s_part, copy[TableRegion.FirstRow]);
        Assert.IsNull(first[TableRegion.LastRow]);
        Assert.IsNotNull(history.Undo());
        Assert.IsNull(copy[TableRegion.LastRow]);
        Assert.IsNotNull(history.Undo());
        Assert.HasCount(1, styles);
        Assert.IsNotNull(history.Redo());
        Assert.HasCount(2, styles);
    }

    [TestMethod]
    public void Remove_RefusesAStyleThatATableRefersTo()
    {
        using Presentation presentation = NewPresentation();
        TableStyle style = presentation.TableStyles.AddCustom("Used");
        Table table = Add(presentation, 1, 1);
        table.Style = new TableStyleIdReference(style.StyleId);

        _ = Assert.ThrowsExactly<InvalidOperationException>(() => presentation.TableStyles.Remove(style));
        table.Style = new NoTableStyle();
        presentation.TableStyles.Remove(style);

        Assert.IsEmpty(presentation.TableStyles);
        _ = Assert.ThrowsExactly<ArgumentException>(() => presentation.TableStyles.Remove(style));
    }

    [TestMethod]
    public void APictureFill_CannotBeGivenToAStyle()
    {
        using Presentation presentation = NewPresentation();
        TableStyle style = presentation.TableStyles.AddCustom("Plain");
        var background = new TableBackgroundStyle(new DirectStyledFill(new PictureFill(new Blip(PowerSharp.Tests.Formats.Pptx.Tables.TableHarness.Png))), null);

        _ = Assert.ThrowsExactly<ArgumentException>(() => style.Background = background);
        Assert.IsNull(style.Background);
    }
}

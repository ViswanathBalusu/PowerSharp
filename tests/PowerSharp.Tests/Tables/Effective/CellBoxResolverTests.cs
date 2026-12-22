// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives;
using PowerSharp.RichText;
using PowerSharp.Tables;
using PowerSharp.Tables.Effective;
using PowerSharp.Testing;
using static PowerSharp.Tests.Agent.Refs.RefFixtures;
using static PowerSharp.Tests.Tables.TableEditFixtures;

namespace PowerSharp.Tests.Tables.Effective;

/// <summary>Cell text-box defaults (FR-TBL-084).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TBL-084")]
public sealed class CellBoxResolverTests
{
    [TestMethod]
    public void NothingDeclared_GivesTheSchemaDefaults()
    {
        using Presentation presentation = NewPresentation();
        TableCell cell = Add(presentation, 1, 1)[0, 0];
        long version = presentation.Version;

        EffectiveCellBox box = CellBoxResolver.Resolve(cell);

        Assert.AreEqual(91_440, box.MarginLeft.Value.Emu);
        Assert.AreEqual(91_440, box.MarginRight.Value.Emu);
        Assert.AreEqual(45_720, box.MarginTop.Value.Emu);
        Assert.AreEqual(45_720, box.MarginBottom.Value.Emu);
        Assert.AreEqual(TextAnchor.Top, box.Anchor.Value);
        Assert.IsFalse(box.AnchorCenter.Value);
        Assert.AreEqual(VerticalTextKind.Horizontal, box.Vertical.Value);
        Assert.AreEqual(TextHorizontalOverflow.Clip, box.HorizontalOverflow.Value);
        Assert.AreEqual(SourceLevel.BuiltInDefault, box.Anchor.Source);
        Assert.AreEqual(version, presentation.Version);
    }

    [TestMethod]
    public void DeclaredValuesWin()
    {
        using Presentation presentation = NewPresentation();
        TableCell cell = Add(presentation, 1, 1)[0, 0];
        cell.Format.MarginLeft = new Length(5);
        cell.Format.Anchor = TextAnchor.Bottom;
        cell.Format.AnchorCenter = true;
        cell.Format.Vertical = VerticalTextKind.Vertical270;
        cell.Format.HorizontalOverflow = TextHorizontalOverflow.Overflow;

        EffectiveCellBox box = CellBoxResolver.Resolve(cell);

        Assert.AreEqual(5, box.MarginLeft.Value.Emu);
        Assert.AreEqual(SourceLevel.Declared, box.MarginLeft.Source);
        Assert.AreEqual(SourceLevel.BuiltInDefault, box.MarginRight.Source);
        Assert.AreEqual(TextAnchor.Bottom, box.Anchor.Value);
        Assert.IsTrue(box.AnchorCenter.Value);
        Assert.AreEqual(VerticalTextKind.Vertical270, box.Vertical.Value);
        Assert.AreEqual(TextHorizontalOverflow.Overflow, box.HorizontalOverflow.Value);
    }
}

// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Tables;
using PowerSharp.Testing;
using static PowerSharp.Tests.Formats.Pptx.Tables.TableStylesHarness;

namespace PowerSharp.Tests.Formats.Pptx.Tables;

/// <summary>Reading the table styles part (SR-TBL-030 to SR-TBL-036).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-TBL-030")]
[Requirement("SR-TBL-031")]
[Requirement("SR-TBL-032")]
[Requirement("SR-TBL-033")]
[Requirement("SR-TBL-034")]
[Requirement("SR-TBL-035")]
[Requirement("SR-TBL-036")]
public sealed class TableStylesPartReaderTests
{
    [TestMethod]
    public void EveryElementOfAStyle_IsMapped()
    {
        using Presentation presentation = Read(Part(StyleXml(FullStyle), " def=\"" + Style + "\""));

        Assert.AreEqual(new Guid(Style), presentation.TableStyles.DefaultStyleId);
        TableStyle style = presentation.TableStyles.Single();
        Assert.AreEqual(new Guid(Style), style.StyleId);
        Assert.AreEqual("Custom", style.Name);
        Assert.IsNull(style.BuiltIn);
        Assert.IsInstanceOfType<DirectStyledFill>(style.Background!.Fill);
        Assert.AreEqual(2, ((ReferencedStyledEffect)style.Background.Effect!).Index);

        TableStylePart whole = style[TableRegion.WholeTable]!;
        Assert.AreEqual(OnOffStyle.Off, whole.Text!.Bold);
        Assert.AreEqual(OnOffStyle.Default, whole.Text.Italic);
        Assert.AreEqual(TableFontIndex.Minor, ((ReferencedTableFontStyle)whole.Text.Font!).Index);
        Assert.IsNotNull(whole.Text.Color);
        Assert.AreEqual(12_700, ((DirectStyledLine)whole.Cell!.Borders!.Left!).Line.Width!.Value.Emu);
        Assert.AreEqual(1, ((ReferencedStyledLine)whole.Cell.Borders.InsideHorizontal!).Index);
        Assert.IsNull(whole.Cell.Borders.Right);
        Assert.AreEqual(1, ((ReferencedStyledFill)whole.Cell.Fill!).Index);

        TableStylePart first = style[TableRegion.FirstRow]!;
        var font = (TypefaceTableFontStyle)first.Text!.Font!;
        Assert.AreEqual("Aptos", font.Latin!.Typeface);
        Assert.AreEqual((byte)134, font.Latin.Charset);
        Assert.AreEqual(new DirectStyledFill(Fill.None), first.Cell!.Fill);
        Assert.AreEqual(PresetMaterial.Metal, first.Cell.Cell3D!.Material);
        Assert.AreEqual(new Length(100), first.Cell.Cell3D.Bevel!.Width);
        Assert.IsNull(style[TableRegion.LastRow]);
    }

    [TestMethod]
    public void APartWithoutDef_DefaultsToMediumStyle2Accent1()
    {
        using Presentation presentation = Read(Part(string.Empty, string.Empty));

        Assert.AreEqual(new Guid("5C22544A-7EE6-4342-B048-85BDC9FD1C3A"), presentation.TableStyles.DefaultStyleId);
        Assert.IsEmpty(presentation.TableStyles);
    }
}

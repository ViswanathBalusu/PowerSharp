// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using System.Xml.Linq;
using PowerSharp.Formatting;
using PowerSharp.Primitives.Colors;
using PowerSharp.Tables;
using PowerSharp.Testing;
using static PowerSharp.Tests.Formats.Pptx.Tables.TableStylesHarness;

namespace PowerSharp.Tests.Formats.Pptx.Tables;

/// <summary>Writing the table styles part (SR-TBL-031, SR-TBL-038, SR-TBL-039).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-TBL-031")]
[Requirement("SR-TBL-038")]
[Requirement("SR-TBL-039")]
public sealed class TableStylesPartWriterTests
{
    private const string Unknown = "<a:extLst><a:ext uri=\"{22222222-2222-2222-2222-222222222222}\" /></a:extLst>";

    private static readonly string[] s_edited = ["tblBg", "wholeTbl", "firstRow"];

    private static readonly string[] s_schemaOrder =
        ["wholeTbl", "band1H", "band2H", "band1V", "band2V", "lastCol", "firstCol", "lastRow", "seCell", "swCell", "firstRow", "neCell", "nwCell"];

    private static XName Name(string local)
    {
        return XName.Get(local, A);
    }

    [TestMethod]
    public void AnUneditedPart_IsWrittenAsItWas()
    {
        string part = Part(StyleXml(FullStyle + Unknown));
        using Presentation presentation = Read(part);

        AssertSame(part, Write(presentation));
    }

    [TestMethod]
    public void AnEditedRegion_IsWrittenFromTheModel_AndReadsBackTheSame()
    {
        using Presentation presentation = Read(Part(StyleXml(FullStyle)));
        TableStyle style = presentation.TableStyles.Single();
        TableStylePart whole = style[TableRegion.WholeTable]!;
        TableStylePart first = style[TableRegion.FirstRow]!;

        // New instances with the same content, so that every part is written from the model.
        style[TableRegion.WholeTable] = null;
        style[TableRegion.WholeTable] = whole with { };
        style[TableRegion.FirstRow] = null;
        style[TableRegion.FirstRow] = first with { };
        style.Background = style.Background! with { };
        XElement written = Write(presentation);
        using Presentation again = Read(written.ToString(System.Xml.Linq.SaveOptions.DisableFormatting));
        TableStyle reread = again.TableStyles.Single();

        CollectionAssert.AreEqual(
            s_edited,
            written.Element(Name("tblStyle"))!.Elements().Select(static e => e.Name.LocalName).ToArray());
        Assert.AreEqual(whole.Text, reread[TableRegion.WholeTable]!.Text);
        Assert.AreEqual(whole.Cell!.Fill, reread[TableRegion.WholeTable]!.Cell!.Fill);
        Assert.AreEqual(whole.Cell.Borders, reread[TableRegion.WholeTable]!.Cell!.Borders);
        Assert.AreEqual(first.Text, reread[TableRegion.FirstRow]!.Text);
        Assert.AreEqual(first.Cell, reread[TableRegion.FirstRow]!.Cell);
        Assert.AreEqual(style.Background, reread.Background);
    }

    [TestMethod]
    public void Regions_AreWrittenInSchemaOrder()
    {
        using Presentation presentation = Read(Part(string.Empty, string.Empty));
        TableStyle style = presentation.TableStyles.AddCustom("All");
        var part = new TableStylePart(null, new TableCellStyle(null, new DirectStyledFill(Fill.Solid(ColorSpec.FromSrgb(1, 2, 3))), null));
        foreach (TableRegion region in Enum.GetValues<TableRegion>())
        {
            style[region] = part;
        }

        XElement written = Write(presentation);

        Assert.AreEqual("{5C22544A-7EE6-4342-B048-85BDC9FD1C3A}", (string?)written.Attribute("def"));
        CollectionAssert.AreEqual(
            s_schemaOrder,
            written.Element(Name("tblStyle"))!.Elements().Select(static e => e.Name.LocalName).ToArray());
    }

    [TestMethod]
    public void CustomStyleIdentifiers_FollowFromSeedAndName()
    {
        using Presentation one = Read(Part(string.Empty));
        using Presentation two = Read(Part(string.Empty));

        Guid first = one.TableStyles.AddCustom("Brand").StyleId;

        Assert.AreEqual(first, two.TableStyles.AddCustom("Brand").StyleId);
        Assert.AreNotEqual(first, one.TableStyles.AddCustom("Brand").StyleId);
        Assert.AreNotEqual(first, two.TableStyles.AddCustom("Other").StyleId);
    }
}

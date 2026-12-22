// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using System.Xml.Linq;
using PowerSharp.Tables;
using PowerSharp.Testing;
using static PowerSharp.Tests.Formats.Pptx.Tables.TableHarness;

namespace PowerSharp.Tests.Formats.Pptx.Tables;

/// <summary>Inline styles of a table (FR-TBL-066, SR-TBL-037).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TBL-066")]
[Requirement("SR-TBL-037")]
public sealed class InlineTableStyleTests
{
    private const string Inline = "<a:tableStyle styleId=\"" + TableStylesHarness.Style + "\" styleName=\"Inline\">" + TableStylesHarness.FullStyle + "</a:tableStyle>";

    private static readonly string[] s_remaining = ["tblBg", "wholeTbl"];

    private static Reading ReadInline()
    {
        return Read(Tbl("<a:tblPr firstRow=\"1\">" + Inline + "</a:tblPr>" + Grid(1)));
    }

    private static XElement Style(Reading reading)
    {
        return Write(reading).Descendants(XName.Get("tableStyle", A)).Single();
    }

    [TestMethod]
    public void AnInlineStyle_IsModeled_AndWrittenBackAsItWas()
    {
        Reading reading = ReadInline();

        TableStyle style = ((InlineTableStyleReference)reading.Table.Style).Style;
        Assert.AreEqual("Inline", style.Name);
        Assert.AreEqual(OnOffStyle.On, style[TableRegion.FirstRow]!.Text!.Bold);
        AssertXml(XElement.Parse(Inline.Replace("<a:tableStyle ", "<a:tableStyle xmlns:a=\"" + A + "\" ", StringComparison.Ordinal)), Style(reading), "inline");
    }

    [TestMethod]
    public void AnEditedInlineStyle_IsWrittenFromTheModel_Once()
    {
        Reading reading = ReadInline();
        TableStyle style = ((InlineTableStyleReference)reading.Table.Style).Style;

        style.Name = "Changed";
        style[TableRegion.FirstRow] = null;
        XElement written = Style(reading);

        Assert.AreEqual("Changed", (string?)written.Attribute("styleName"));
        CollectionAssert.AreEqual(s_remaining, written.Elements().Select(static e => e.Name.LocalName).ToArray());
    }
}

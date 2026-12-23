// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using System.Xml.Linq;
using PowerSharp.Tables;
using PowerSharp.Testing;
using static PowerSharp.Tests.Formats.Pptx.Tables.TableHarness;

namespace PowerSharp.Tests.Tables;

/// <summary>Table style references and the built-in GUID table (FR-TBL-004, SR-TBL-005, IR-TBL-005).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TBL-004")]
[Requirement("SR-TBL-005")]
[Requirement("IR-TBL-005")]
public sealed class TableStyleReferenceTests
{
    private const string Medium = "{5C22544A-7EE6-4342-B048-85BDC9FD1C3A}";

    private static Reading ReadStyle(string content)
    {
        return Read(Tbl("<a:tblPr>" + content + "</a:tblPr>" + Grid(1)));
    }

    private static string? WrittenId(Reading reading)
    {
        return Write(reading).Descendants(XName.Get("tableStyleId", A)).SingleOrDefault()?.Value;
    }

    [TestMethod]
    public void TheListedGuids_AreUnique_AndEveryOneRoundTrips()
    {
        BuiltInTableStyle[] styles = Enum.GetValues<BuiltInTableStyle>();
        Assert.HasCount(74, styles);
        Assert.AreEqual(74, BuiltInTableStyleIds.Count);
        Assert.AreEqual(74, styles.Select(BuiltInTableStyleIds.IdOf).Distinct().Count());
        Assert.AreEqual(74, styles.Select(BuiltInTableStyleIds.NameOf).Distinct().Count());
        foreach (BuiltInTableStyle style in styles)
        {
            string id = BuiltInTableStyleIds.IdOf(style).ToString("B").ToUpperInvariant();
            Reading reading = ReadStyle("<a:tableStyleId>" + id + "</a:tableStyleId>");
            Assert.AreEqual(new BuiltInTableStyleReference(style), reading.Table.Style);
            Assert.AreEqual(id, WrittenId(reading));
        }
    }

    [TestMethod]
    [DataRow(BuiltInTableStyle.NoStyleNoGrid, "2D5ABB26-0587-4C30-8999-92F81FD0307C", "No Style, No Grid")]
    [DataRow(BuiltInTableStyle.LightStyle1, "9D7B26C5-4107-4FEC-AEDC-1716B250A1EF", "Light Style 1")]
    [DataRow(BuiltInTableStyle.MediumStyle2Accent2, "21E4AEA4-8DFA-4A89-87EB-49C32662AFE0", "Medium Style 2 - Accent 2")]
    [DataRow(BuiltInTableStyle.MediumStyle2Accent6, "93296810-A885-4BE3-A3E7-6D5BEEA58F35", "Medium Style 2 - Accent 6")]
    [DataRow(BuiltInTableStyle.MediumStyle2Accent1, "5C22544A-7EE6-4342-B048-85BDC9FD1C3A", "Medium Style 2 - Accent 1")]
    [DataRow(BuiltInTableStyle.DarkStyle2Accent5Accent6, "46F890A9-2807-4EBB-B81D-B2AA78EC7F39", "Dark Style 2 - Accent 5/Accent 6")]
    public void KnownStyles_HaveTheGuidAndNameThatPowerPointReports(BuiltInTableStyle style, string id, string name)
    {
        Assert.AreEqual(new Guid(id), BuiltInTableStyleIds.IdOf(style));
        Assert.AreEqual(name, BuiltInTableStyleIds.NameOf(style));
    }

    [TestMethod]
    public void Identifiers_AreReadCaseInsensitively_AndWrittenUpperCase()
    {
        Reading reading = ReadStyle("<a:tableStyleId>{5c22544a-7ee6-4342-b048-85bdc9fd1c3a}</a:tableStyleId>");

        Assert.AreEqual(new BuiltInTableStyleReference(BuiltInTableStyle.MediumStyle2Accent1), reading.Table.Style);
        Assert.AreEqual(Medium, WrittenId(reading));
    }

    [TestMethod]
    public void AnotherGuid_IsAnIdReference()
    {
        Reading reading = ReadStyle("<a:tableStyleId>{11111111-2222-3333-4444-555555555555}</a:tableStyleId>");

        Assert.AreEqual(new TableStyleIdReference(new Guid("11111111-2222-3333-4444-555555555555")), reading.Table.Style);
        Assert.AreEqual("{11111111-2222-3333-4444-555555555555}", WrittenId(reading));
    }

    // A deck that uses a style that is neither built in nor defined must keep it.
    [TestMethod]
    public void UnlistedStyle_IsLoadedAndSavedUnchanged()
    {
        const string Properties = "<a:tblPr firstRow=\"1\" bandRow=\"1\"><a:tableStyleId>{0F1E2D3C-4B5A-4978-8796-A5B4C3D2E1F0}</a:tableStyleId></a:tblPr>";
        Reading reading = Read(Tbl(Properties + Grid(1)));

        Assert.AreEqual(new TableStyleIdReference(new Guid("0F1E2D3C-4B5A-4978-8796-A5B4C3D2E1F0")), reading.Table.Style);
        XElement written = Write(reading).Descendants(XName.Get("tblPr", A)).Single();
        AssertXml(XElement.Parse(Properties.Replace("<a:tblPr", "<a:tblPr xmlns:a=\"" + A + "\"", StringComparison.Ordinal)), written, "unchanged");
    }

    [TestMethod]
    public void ChangingTheStyle_WritesTheNewOne_OrNone()
    {
        Reading reading = ReadStyle("<a:tableStyleId>" + Medium + "</a:tableStyleId>");

        reading.Table.Style = new BuiltInTableStyleReference(BuiltInTableStyle.DarkStyle1);
        Assert.AreEqual("{E8034E78-7F5D-4C2E-B375-FC64B27BC917}", WrittenId(reading));
        reading.Table.Style = new NoTableStyle();
        Assert.IsNull(WrittenId(reading));
    }

    [TestMethod]
    public void NewStyle_OnATableWithoutProperties_IsWritten()
    {
        Reading reading = Read(Tbl(Grid(1)));
        Assert.AreEqual(new NoTableStyle(), reading.Table.Style);

        reading.Table.Style = new BuiltInTableStyleReference(BuiltInTableStyle.MediumStyle2Accent1);

        Assert.AreEqual(Medium, WrittenId(reading));
    }

    [TestMethod]
    public void UnreadableIdentifier_StaysAsItIs()
    {
        Reading reading = ReadStyle("<a:tableStyleId>not a guid</a:tableStyleId>");

        Assert.AreEqual(new NoTableStyle(), reading.Table.Style);
        Assert.AreEqual("not a guid", WrittenId(reading));
    }

    [TestMethod]
    public void InlineStyle_IsDistinguished_AndCannotBeAssigned()
    {
        Reading reading = ReadStyle("<a:tableStyle styleId=\"" + Medium + "\" styleName=\"S\"/>");

        Assert.IsInstanceOfType<InlineTableStyleReference>(reading.Table.Style);
        _ = Assert.ThrowsExactly<ArgumentException>(() => Read(Tbl(Grid(1))).Table.Style = reading.Table.Style);
        reading.Table.Style = new NoTableStyle();
        Assert.IsFalse(Write(reading).Descendants(XName.Get("tableStyle", A)).Any());
    }
}

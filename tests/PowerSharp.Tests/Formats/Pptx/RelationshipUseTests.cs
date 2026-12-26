// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using PowerSharp.Formats.Pptx;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Pptx;

/// <summary>The look at the bytes of a part that says which relationships its XML can name (NFR-ANI-002): it may give too many, never too few.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("NFR-ANI-002")]
public sealed class RelationshipUseTests
{
    private static readonly string[] s_ids = ["rId1", "rId2", "rId10"];

    [TestMethod]
    [DataRow("<a r:id=\"rId1\"/>", "rId1")]
    [DataRow("<a r:id='rId2'/>", "rId2")]
    [DataRow("<a r:id = \"rId10\" b=\"rId1\"/>", "rId1,rId10")]
    [DataRow("<a r:id=\"rId100\" b=\"rId\" c=\"\" d=\"xrId1\"/>", "")]
    [DataRow("<a>it's \"rId2</a>", "")]
    [DataRow("<a>it's</a><b id='rId2'/>", "rId2")]
    [DataRow("<a b=\"\u00e4\" id=\"rId2\"/>", "rId2")]
    [DataRow("<a b=\"rId1", "")]
    public void FindQuoted_FindsWhatStandsBetweenQuotes(string xml, string expected)
    {
        Assert.AreEqual(expected, Find(Encoding.UTF8.GetBytes(xml)));
    }

    [TestMethod]
    [DataRow("<a r:id=\"r1\"/>", true)]
    [DataRow("<?xml version=\"1.0\"?><a b=\"&lt;\" r:id=\"r1\"/>", true)]
    [DataRow("<a>=\"r1\"</a>", false)]
    [DataRow("<a>=\"r1\"<b c=\"r1\"/></a>", true)]
    [DataRow("<a b='=\"r1\"'/>", false)]
    [DataRow("<a r:id='r1'/>", false)]
    [DataRow("<a r:id=\"r11\"/>", false)]
    [DataRow("<a><!-- <b c=\"r1\"/> --></a>", false)]
    [DataRow("<a><![CDATA[<b c=\"r1\"/>]]></a>", false)]
    [DataRow("<a><?p <b c=\"r1\"/>?></a>", false)]
    [DataRow("", false)]
    public void AreAllNamed_IsTrue_OnlyForValuesOfAttributes(string xml, bool expected)
    {
        Assert.AreEqual(expected, RelationshipUse.AreAllNamed(System.Text.Encoding.UTF8.GetBytes(xml), new HashSet<string>(StringComparer.Ordinal) { "r1" }));
    }

    [TestMethod]
    public void AreAllNamed_NeedsEveryIdentifier()
    {
        Assert.IsTrue(RelationshipUse.AreAllNamed(default, []));
        Assert.IsTrue(RelationshipUse.AreAllNamed("<a b=\"r2\" c=\"r1\"/>"u8, new HashSet<string>(StringComparer.Ordinal) { "r1", "r2" }));
        Assert.IsFalse(RelationshipUse.AreAllNamed("<a b=\"r2\" c=\"r1\"/>"u8, new HashSet<string>(StringComparer.Ordinal) { "r1", "r3" }));
    }

    [TestMethod]
    public void FindQuoted_GivesAll_WhereTheBytesDoNotTell()
    {
        const string All = "rId1,rId10,rId2";
        Assert.AreEqual(All, Find(Encoding.UTF8.GetBytes("<a r:id=\"rId&#49;\"/>")));
        Assert.AreEqual(All, Find([.. Encoding.Unicode.GetPreamble(), .. Encoding.Unicode.GetBytes("<a r:id=\"rId1\"/>")]));
        Assert.AreEqual(All, Find(Encoding.BigEndianUnicode.GetBytes("<a r:id=\"rId1\"/>")));
        Assert.AreEqual(All, Find(Encoding.Unicode.GetBytes("<a r:id=\"rId1\"/>")));
        Assert.HasCount(1, RelationshipUse.FindQuoted("<a b=\"1\"/>"u8, new HashSet<string>(StringComparer.Ordinal) { "\u00e4" }));
    }

    private static string Find(byte[] xml)
    {
        // A few identifiers are searched for one by one, and many are looked up at each quote.
        string few = Join(s_ids);
        Assert.AreEqual(few, Join([.. s_ids, .. Enumerable.Range(0, 20).Select(static i => "other" + i.ToString(CultureInfo.InvariantCulture))]));
        return few;

        string Join(string[] ids)
        {
            return string.Join(',', RelationshipUse.FindQuoted(xml, new HashSet<string>(ids, StringComparer.Ordinal)).Where(static id => id.StartsWith('r')).Order(StringComparer.Ordinal));
        }
    }
}

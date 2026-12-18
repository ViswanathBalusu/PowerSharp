// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Packaging.Mce;
using PowerSharp.Testing;

namespace PowerSharp.Packaging.Tests.Mce;

/// <summary>
/// Tests of <see cref="UnderstoodNamespaces"/> (T06.03.06, spec 06 sections 6.8 and 6.9): the default set for milestone M1, the namespaces
/// that later milestones add, the two namespaces that every set understands, and <c>With</c> and <c>Without</c>. The expected names are
/// typed from the tables of the spec, not read from the generated code.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PKG-260")]
[Requirement("FR-PKG-261")]
[Requirement("FR-PKG-262")]
[Requirement("FR-PKG-263")]
public sealed class UnderstoodNamespacesTests
{
    private const string Mce = "http://schemas.openxmlformats.org/markup-compatibility/2006";
    private const string Xml = "http://www.w3.org/XML/1998/namespace";

    private static readonly int[] s_owners21 = [21];
    private static readonly int[] s_owners9To11 = [9, 10, 11];
    private static readonly int[] s_owners6 = [6];
    private static readonly int[] s_owners10And14 = [10, 14];

    // Section 6.8 rows with milestone M1, with the Strict names of section 6.9 (p, a, r, pic, ep, cuspr, vt, ds).
    private static readonly string[] s_understoodAtM1 =
    [
        "http://schemas.openxmlformats.org/presentationml/2006/main",
        "http://purl.oclc.org/ooxml/presentationml/main",
        "http://schemas.openxmlformats.org/drawingml/2006/main",
        "http://purl.oclc.org/ooxml/drawingml/main",
        "http://schemas.openxmlformats.org/officeDocument/2006/relationships",
        "http://purl.oclc.org/ooxml/officeDocument/relationships",
        "http://schemas.openxmlformats.org/drawingml/2006/picture",
        "http://purl.oclc.org/ooxml/drawingml/picture",
        "http://schemas.openxmlformats.org/officeDocument/2006/extended-properties",
        "http://purl.oclc.org/ooxml/officeDocument/extendedProperties",
        "http://schemas.openxmlformats.org/officeDocument/2006/custom-properties",
        "http://purl.oclc.org/ooxml/officeDocument/customProperties",
        "http://schemas.openxmlformats.org/officeDocument/2006/docPropsVTypes",
        "http://purl.oclc.org/ooxml/officeDocument/docPropsVTypes",
        "http://schemas.openxmlformats.org/officeDocument/2006/customXml",
        "http://purl.oclc.org/ooxml/officeDocument/customXml",
        "http://schemas.microsoft.com/office/drawing/2014/main",
        "http://schemas.microsoft.com/office/powerpoint/2018/8/main",
        "http://schemas.microsoft.com/office/powerpoint/2013/main/command",
        "http://schemas.microsoft.com/office/drawing/2013/main/command",
        "http://schemas.microsoft.com/office/thememl/2012/main",
    ];

    // Section 6.8 rows with a later milestone: not understood at M1, so that their content is preserved (FR-PKG-261).
    private static readonly string[] s_understoodLater =
    [
        "http://schemas.openxmlformats.org/drawingml/2006/chart",
        "http://purl.oclc.org/ooxml/drawingml/chart",
        "http://schemas.openxmlformats.org/drawingml/2006/diagram",
        "http://purl.oclc.org/ooxml/drawingml/diagram",
        "http://schemas.openxmlformats.org/drawingml/2006/chartDrawing",
        "http://purl.oclc.org/ooxml/drawingml/chartDrawing",
        "http://schemas.openxmlformats.org/drawingml/2006/lockedCanvas",
        "http://purl.oclc.org/ooxml/drawingml/lockedCanvas",
        "http://schemas.openxmlformats.org/officeDocument/2006/math",
        "http://purl.oclc.org/ooxml/officeDocument/math",
        "urn:schemas-microsoft-com:vml",
        "urn:schemas-microsoft-com:office:office",
        "urn:schemas-microsoft-com:office:powerpoint",
        "http://schemas.microsoft.com/office/powerpoint/2010/main",
        "http://schemas.microsoft.com/office/powerpoint/2012/main",
        "http://schemas.microsoft.com/office/drawing/2010/main",
        "http://schemas.microsoft.com/office/drawing/2016/SVG/main",
        "http://schemas.microsoft.com/office/drawing/2007/8/2/chart",
        "http://schemas.microsoft.com/office/drawing/2012/chart",
        "http://schemas.microsoft.com/office/drawing/2014/chart",
        "http://schemas.microsoft.com/office/drawing/2014/chartex",
        "http://schemas.microsoft.com/office/drawing/2012/chartStyle",
        "http://schemas.microsoft.com/office/drawing/2015/9/8/chartex",
        "http://schemas.microsoft.com/office/drawing/2015/10/21/chartex",
        "http://schemas.microsoft.com/office/drawing/2016/5/9/chartex",
        "http://schemas.microsoft.com/office/drawing/2016/5/10/chartex",
        "http://schemas.microsoft.com/office/drawing/2016/5/11/chartex",
        "http://schemas.microsoft.com/office/drawing/2016/5/12/chartex",
        "http://schemas.microsoft.com/office/drawing/2016/5/13/chartex",
        "http://schemas.microsoft.com/office/drawing/2016/5/14/chartex",
        "http://schemas.microsoft.com/office/drawing/2008/diagram",
        "http://schemas.microsoft.com/office/drawing/2017/model3d",
        "http://schemas.microsoft.com/office/drawing/2016/ink",
    ];

    [TestMethod]
    public void Default_UnderstandsEveryNamespaceOfMilestoneM1_TransitionalAndStrict()
    {
        UnderstoodNamespaces set = UnderstoodNamespaces.Default;

        foreach (string uri in s_understoodAtM1)
        {
            Assert.IsTrue(set.IsUnderstood(uri), uri);
        }
    }

    [TestMethod]
    public void Default_DoesNotUnderstandNamespacesThatLaterMilestonesAdd()
    {
        UnderstoodNamespaces set = UnderstoodNamespaces.Default;

        foreach (string uri in s_understoodLater)
        {
            Assert.IsFalse(set.IsUnderstood(uri), uri);
        }
    }

    [TestMethod]
    public void Default_HoldsExactlyTheNamespacesOfMilestoneM1()
    {
        Assert.AreEqual("M1", UnderstoodNamespaces.DefaultMilestone);

        CollectionAssert.AreEquivalent(s_understoodAtM1, UnderstoodNamespaces.Default.Namespaces.ToArray());
    }

    [TestMethod]
    public void IsUnderstood_McAndXmlNamespaces_AreUnderstoodInEverySet()
    {
        UnderstoodNamespaces empty = UnderstoodNamespaces.Default.Without([.. s_understoodAtM1]);

        Assert.AreEqual(0, empty.Namespaces.Count);
        Assert.IsTrue(empty.IsUnderstood(Mce));
        Assert.IsTrue(empty.IsUnderstood(Xml));
        Assert.IsTrue(UnderstoodNamespaces.Default.IsUnderstood(Mce));
        Assert.IsTrue(UnderstoodNamespaces.Default.IsUnderstood(Xml));
    }

    [TestMethod]
    public void IsUnderstood_NamesThatDifferInCaseOrTrailingCharacters_AreNotUnderstood()
    {
        UnderstoodNamespaces set = UnderstoodNamespaces.Default;

        Assert.IsFalse(set.IsUnderstood("http://schemas.openxmlformats.org/presentationml/2006/MAIN"));
        Assert.IsFalse(set.IsUnderstood("http://schemas.openxmlformats.org/presentationml/2006/main/"));
        Assert.IsFalse(set.IsUnderstood("HTTP://schemas.openxmlformats.org/presentationml/2006/main"));
        Assert.IsFalse(set.IsUnderstood(" http://schemas.openxmlformats.org/presentationml/2006/main"));
    }

    [TestMethod]
    public void IsUnderstood_EmptyNamespace_IsNotUnderstood()
    {
        Assert.IsFalse(UnderstoodNamespaces.Default.IsUnderstood(string.Empty));
    }

    [TestMethod]
    public void IsUnderstood_NullName_Throws()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => UnderstoodNamespaces.Default.IsUnderstood(null!));
    }

    [TestMethod]
    public void With_AddsNamespacesWithoutChangingTheReceiver()
    {
        const string P14 = "http://schemas.microsoft.com/office/powerpoint/2010/main";
        const string Custom = "urn:example:custom";

        UnderstoodNamespaces extended = UnderstoodNamespaces.Default.With(P14, Custom);

        Assert.IsTrue(extended.IsUnderstood(P14));
        Assert.IsTrue(extended.IsUnderstood(Custom));
        Assert.IsTrue(extended.IsUnderstood("http://schemas.openxmlformats.org/presentationml/2006/main"));
        Assert.AreEqual(s_understoodAtM1.Length + 2, extended.Namespaces.Count);
        Assert.IsFalse(UnderstoodNamespaces.Default.IsUnderstood(P14));
        Assert.IsFalse(UnderstoodNamespaces.Default.IsUnderstood(Custom));
    }

    [TestMethod]
    public void With_NamesTheSetUnderstandsAlready_ReturnsTheSameSet()
    {
        UnderstoodNamespaces set = UnderstoodNamespaces.Default;

        Assert.AreSame(set, set.With("http://schemas.openxmlformats.org/presentationml/2006/main"));
        Assert.AreSame(set, set.With());
    }

    [TestMethod]
    public void With_RepeatedNames_CountOnce()
    {
        UnderstoodNamespaces extended = UnderstoodNamespaces.Default.With("urn:example:a", "urn:example:a");

        Assert.AreEqual(s_understoodAtM1.Length + 1, extended.Namespaces.Count);
    }

    [TestMethod]
    public void With_McAndXmlNamespaces_ChangeNothing()
    {
        UnderstoodNamespaces extended = UnderstoodNamespaces.Default.With(Mce, Xml);

        Assert.AreSame(UnderstoodNamespaces.Default, extended);
        Assert.IsTrue(extended.IsUnderstood(Mce));
        Assert.IsTrue(extended.IsUnderstood(Xml));
    }

    [TestMethod]
    public void Without_RemovesNamespacesWithoutChangingTheReceiver()
    {
        const string P = "http://schemas.openxmlformats.org/presentationml/2006/main";
        const string PStrict = "http://purl.oclc.org/ooxml/presentationml/main";

        UnderstoodNamespaces reduced = UnderstoodNamespaces.Default.Without(P);

        Assert.IsFalse(reduced.IsUnderstood(P));
        Assert.IsTrue(reduced.IsUnderstood(PStrict), "The Strict name is a name of its own.");
        Assert.IsTrue(reduced.IsUnderstood("http://schemas.openxmlformats.org/drawingml/2006/main"));
        Assert.AreEqual(s_understoodAtM1.Length - 1, reduced.Namespaces.Count);
        Assert.IsTrue(UnderstoodNamespaces.Default.IsUnderstood(P));
    }

    [TestMethod]
    public void Without_NamesThatAreNotInTheSet_ReturnsTheSameSet()
    {
        UnderstoodNamespaces set = UnderstoodNamespaces.Default;

        Assert.AreSame(set, set.Without("urn:example:absent"));
        Assert.AreSame(set, set.Without());
    }

    [TestMethod]
    public void Without_McAndXmlNamespaces_CannotTakeThemAway()
    {
        UnderstoodNamespaces set = UnderstoodNamespaces.Default.Without(Mce, Xml);

        Assert.AreSame(UnderstoodNamespaces.Default, set);
        Assert.IsTrue(set.IsUnderstood(Mce));
        Assert.IsTrue(set.IsUnderstood(Xml));
    }

    [TestMethod]
    public void WithAndWithout_Chain_BuildACustomSet()
    {
        UnderstoodNamespaces custom = UnderstoodNamespaces.Default
            .Without("http://schemas.microsoft.com/office/powerpoint/2018/8/main")
            .With("http://schemas.microsoft.com/office/powerpoint/2010/main");

        Assert.IsFalse(custom.IsUnderstood("http://schemas.microsoft.com/office/powerpoint/2018/8/main"));
        Assert.IsTrue(custom.IsUnderstood("http://schemas.microsoft.com/office/powerpoint/2010/main"));
        Assert.AreEqual(s_understoodAtM1.Length, custom.Namespaces.Count);
    }

    [TestMethod]
    public void WithAndWithout_NullArrayOrItem_Throw()
    {
        UnderstoodNamespaces set = UnderstoodNamespaces.Default;

        Assert.ThrowsExactly<ArgumentNullException>(() => set.With((string[])null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => set.With("urn:example:a", null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => set.Without((string[])null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => set.Without("urn:example:a", null!));
    }

    [TestMethod]
    public void WithAndWithout_EmptyName_Throws()
    {
        UnderstoodNamespaces set = UnderstoodNamespaces.Default;

        Assert.ThrowsExactly<ArgumentException>(() => set.With(string.Empty));
        Assert.ThrowsExactly<ArgumentException>(() => set.Without("urn:example:a", string.Empty));
    }

    [TestMethod]
    public void Entries_RecordPrefixOwnersAndMilestoneOfEveryName()
    {
        UnderstoodNamespaces.Entry[] entries = UnderstoodNamespaces.CreateDefaultEntries();

        // Spec 06 section 6.8: p is owned by chapter 21, a by 09 to 11, r by 06, and each M1 row of the table is listed with its Strict name.
        UnderstoodNamespaces.Entry p = entries.Single(e => e.NamespaceUri == "http://schemas.openxmlformats.org/presentationml/2006/main");
        Assert.AreEqual("p", p.Prefix);
        Assert.IsFalse(p.IsStrict);
        CollectionAssert.AreEqual(s_owners21, p.Owners);
        Assert.AreEqual("M1", p.Milestone);

        UnderstoodNamespaces.Entry aStrict = entries.Single(e => e.NamespaceUri == "http://purl.oclc.org/ooxml/drawingml/main");
        Assert.AreEqual("a", aStrict.Prefix);
        Assert.IsTrue(aStrict.IsStrict);
        CollectionAssert.AreEqual(s_owners9To11, aStrict.Owners);

        UnderstoodNamespaces.Entry r = entries.Single(e => e.NamespaceUri == "http://schemas.openxmlformats.org/officeDocument/2006/relationships");
        CollectionAssert.AreEqual(s_owners6, r.Owners);
        Assert.AreEqual(s_understoodAtM1.Length, entries.Length);
        Assert.IsTrue(entries.All(e => e.Owners.Length > 0 && e.Milestone == "M1"));
    }

    [TestMethod]
    public void PendingEntries_AreTheNamespacesThatLaterMilestonesAdd()
    {
        UnderstoodNamespaces.Entry[] pending = UnderstoodNamespaces.CreatePendingEntries();

        CollectionAssert.AreEquivalent(s_understoodLater, pending.Select(e => e.NamespaceUri).ToArray());
        Assert.IsTrue(pending.All(e => e.Milestone is "M2" or "M3" or "M4" or "M5" or "M6" or "M7"));
        UnderstoodNamespaces.Entry a14 = pending.Single(e => e.Prefix == "a14");
        CollectionAssert.AreEqual(s_owners10And14, a14.Owners);
        Assert.AreEqual("M2", a14.Milestone);
        Assert.AreEqual("M4", pending.Single(e => e.Prefix == "p14").Milestone);
    }
}

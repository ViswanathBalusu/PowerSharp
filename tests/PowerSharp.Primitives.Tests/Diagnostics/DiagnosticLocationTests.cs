// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Primitives.Tests.Diagnostics;

/// <summary>Tests of <see cref="DiagnosticLocation"/> and its text form (T05.01.01, FR-DIA-005, FR-DIA-024, SR-DIA-006).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class DiagnosticLocationTests
{
    [TestMethod]
    [Requirement("FR-DIA-005")]
    public void Constructor_NoArguments_LeavesEveryFieldUnknown()
    {
        var location = new DiagnosticLocation();

        Assert.IsNull(location.PartName);
        Assert.IsNull(location.ByteOffset);
        Assert.IsNull(location.Line);
        Assert.IsNull(location.Column);
        Assert.IsNull(location.XmlPath);
        Assert.IsNull(location.RecordPath);
        Assert.IsNull(location.SlideIndex);
        Assert.IsNull(location.PageIndex);
    }

    [TestMethod]
    [Requirement("FR-DIA-005")]
    public void Constructor_AllFields_AreKept()
    {
        var location = new DiagnosticLocation(
            "/ppt/slides/slide2.xml", 4096, 7, 31, "/p:sld/p:cSld/p:spTree", "DocumentContainer/SlideContainer[2]", 1, 3);

        Assert.AreEqual("/ppt/slides/slide2.xml", location.PartName);
        Assert.AreEqual(4096L, location.ByteOffset);
        Assert.AreEqual(7, location.Line);
        Assert.AreEqual(31, location.Column);
        Assert.AreEqual("/p:sld/p:cSld/p:spTree", location.XmlPath);
        Assert.AreEqual("DocumentContainer/SlideContainer[2]", location.RecordPath);
        Assert.AreEqual(1, location.SlideIndex);
        Assert.AreEqual(3, location.PageIndex);
    }

    [TestMethod]
    [Requirement("SR-DIA-006")]
    [DataRow("/ppt/slides/slide1.xml", 12, 40, "/ppt/slides/slide1.xml:12:40")]
    [DataRow("/ppt/slides/slide1.xml", 12, null, "/ppt/slides/slide1.xml:12")]
    [DataRow("/ppt/slides/slide1.xml", null, null, "/ppt/slides/slide1.xml")]
    [DataRow(null, 12, 40, "12:40")]
    [DataRow(null, 12, null, "12")]
    [DataRow(null, null, null, "")]
    [DataRow("deck.pptx", null, 5, "deck.pptx:5")]
    [DataRow("a.xml", 1_234_567, 89, "a.xml:1234567:89")]
    public void ToString_PartLineColumn_OmitsUnknownFields(string? part, int? line, int? column, string expected)
    {
        var location = new DiagnosticLocation(part, Line: line, Column: column);

        Assert.AreEqual(expected, location.ToString());
    }

    [TestMethod]
    [Requirement("SR-DIA-006")]
    public void ToString_OtherFieldsOnly_IsEmptyBecauseTheTextFormHasPartLineAndColumn()
    {
        var location = new DiagnosticLocation(ByteOffset: 10, XmlPath: "/p:sld", RecordPath: "a/b", SlideIndex: 2, PageIndex: 3);

        Assert.AreEqual(string.Empty, location.ToString());
    }

    [TestMethod]
    [Requirement("FR-DIA-009")]
    public void Equality_SameFields_IsEqualAndWithCopiesAreIndependent()
    {
        var first = new DiagnosticLocation("/a.xml", Line: 1, Column: 2);
        var second = new DiagnosticLocation("/a.xml", Line: 1, Column: 2);

        DiagnosticLocation changed = first with { Line = 9 };

        Assert.AreEqual(first, second);
        Assert.AreEqual(first.GetHashCode(), second.GetHashCode());
        Assert.AreEqual(1, first.Line);
        Assert.AreEqual(9, changed.Line);
        Assert.AreNotEqual(first, changed);
    }
}

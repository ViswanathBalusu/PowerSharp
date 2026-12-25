// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using System.Text.RegularExpressions;
using PowerSharp.Export.Pdf.Structure;
using PowerSharp.Export.Pdf.Tests.EndToEnd;
using PowerSharp.Graphics.Tags;
using PowerSharp.Testing;

namespace PowerSharp.Export.Pdf.Tests.StructureTree;

/// <summary>T27.17.02: the structure namespace of PDF 2.0 (ISO 32000-2 section 14.8.6 and annex L).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class StructureNamespaceWriterTests
{
    // The types of ISO 32000-2 section 14.8.4 that have a role; PDF 2.0 dropped Note, which FENote replaces.
    private static readonly string[] s_types =
    [
        "Document", "Part", "Sect", "H1", "H2", "H3", "H4", "H5", "H6", "P", "Span", "L", "LI", "Lbl", "LBody", "Table", "TR", "TH", "TD", "Figure", "Caption", "Formula",
        "FENote", "Link", "Annot",
    ];

    [TestMethod]
    [Requirement("FR-PDF-334")]
    public void EveryRole_HasATypeOfTheNamespace()
    {
        CollectionAssert.AreEquivalent(s_types, Enum.GetValues<StructureRole>().Select(StructureNamespaceWriter.GetTypeName).ToArray());
    }

    [TestMethod]
    [Requirement("FR-PDF-441")]
    public void EveryElement_NamesTheDeclaredNamespace()
    {
        byte[] file = TaggedPdf.Export(
            TaggedPdf.Settings with { MajorVersion = 2, MinorVersion = 0 },
            page => TaggedPdf.Tag(page, StructureRole.Sect, () =>
            {
                TaggedPdf.Tag(page, StructureRole.H1, () => TaggedPdf.Rect(page, 10));
                TaggedPdf.Tag(page, StructureRole.Note, () => TaggedPdf.Rect(page, 20));
            }));

        Assert.AreEqual("Document(Sect(H1[0] FENote[1]))", TaggedPdf.Tree(file));
        Match list = Regex.Match(ExportedPdf.ObjectBody(file, TaggedPdf.Root(file)), @"/Namespaces\[(\d+) 0 R\]", RegexOptions.CultureInvariant);
        Assert.IsTrue(list.Success);
        int space = int.Parse(list.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
        Assert.AreEqual("<</Type/Namespace/NS(http://iso.org/pdf2/ssn)>>", ExportedPdf.ObjectBody(file, space));
        MatchCollection elements = Regex.Matches(ExportedPdf.Latin1(file), "/Type/StructElem.*?endobj", RegexOptions.Singleline | RegexOptions.CultureInvariant);
        Assert.HasCount(4, elements);
        foreach (Match element in elements)
        {
            Assert.AreEqual(space, TaggedPdf.Reference(element.Value, "NS"));
        }

        // The content of a page names the type of its element too.
        Assert.Contains("/FENote <</MCID 1>> BDC", ExportedPdf.ContentStreams(file)[0]);
    }

    [TestMethod]
    [Requirement("FR-PDF-334")]
    public void Pdf1_HasNoNamespace_AndKeepsNote()
    {
        byte[] file = TaggedPdf.Export(TaggedPdf.Settings, static page => TaggedPdf.Tag(page, StructureRole.Note, () => TaggedPdf.Rect(page, 10)));

        Assert.AreEqual("Document(Note[0])", TaggedPdf.Tree(file));
        Assert.DoesNotContain("/NS", ExportedPdf.Latin1(file));
        Assert.DoesNotContain("/Namespace", ExportedPdf.Latin1(file));
    }

    // ISO 14289-2 section 8.2.5.25: a list whose items have labels says how it is numbered. The mark has no name of its own.
    [TestMethod]
    [DataRow(1, "None")]
    [DataRow(2, "Unordered")]
    [Requirement("FR-PDF-338")]
    public void ListWithNamelessMarks_IsUnorderedInPdf20(int major, string numbering)
    {
        byte[] file = TaggedPdf.Export(
            TaggedPdf.Settings with { MajorVersion = major, MinorVersion = major == 2 ? 0 : 7 },
            page => TaggedPdf.Tag(page, StructureRole.L, () => TaggedPdf.Tag(page, StructureRole.LI, () =>
            {
                TaggedPdf.Tag(page, new StructureTag(StructureRole.Lbl, actualText: "\u2013"), () => TaggedPdf.Rect(page, 10));
                TaggedPdf.Tag(page, StructureRole.LBody, () => TaggedPdf.Rect(page, 20));
            })));

        Assert.Contains("/ListNumbering/" + numbering + ">>", TaggedPdf.Elements(file, "L").Single());
    }
}

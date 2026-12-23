// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;
using PowerSharp.Import.Pdf.Content;
using PowerSharp.Import.Pdf.Document;
using PowerSharp.Import.Pdf.Syntax;
using PowerSharp.Import.Pdf.Tests.Fixtures;
using PowerSharp.Testing;

namespace PowerSharp.Import.Pdf.Tests.Document;

/// <summary>Tests of the logical structure (T31.21.01).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMP-109")]
[Requirement("FR-IMP-503")]
public sealed class StructureTreeTests
{
    private const string Paint = "0 0 9 9 re f ";

    private static string Mark(int id)
    {
        return $"/P << /MCID {id} >> BDC {Paint}EMC ";
    }

    // The types of the element of each mark, from the inside to the outside.
    private static string Types(byte[] file, out int damage)
    {
        (string types, int count) = TaggedFile.Read(file, static (document, context) =>
        {
            IReadOnlyList<PageMark> marks = new ContentInterpreter(document).Interpret(document.Pages.Pages[0]).Marks;
            return (string.Join(' ', marks.Select(mark => Chain(document.Structure?.Find(mark.Scope)))), context.Count("PS3104"));
        });
        damage = count;
        return types;
    }

    private static string Chain(StructureElement? element)
    {
        List<string> types = [];
        for (; element is not null; element = element.Parent)
        {
            types.Add(element.Type ?? "?");
        }

        return types.Count == 0 ? "-" : string.Join('<', types);
    }

    [TestMethod]
    public void Identifiers_LeadToElements()
    {
        byte[] file = TaggedFile.Create(Mark(1) + Paint + Mark(0) + Mark(7) + "/Artifact << /MCID 0 >> BDC " + Paint + "EMC", TaggedFile.E("Document", TaggedFile.E("H2", 0), TaggedFile.E("P", 1)));
        Assert.AreEqual("P<Document - H2<Document - -", Types(file, out int damage));
        Assert.AreEqual(0, damage);
    }

    [TestMethod]
    public void AFormHasIdentifiersOfItsOwn_AndCanBeContentAsAWhole()
    {
        // The parent tree has the page at 0, the sequences of the form at 1 and the second form at 2. Objects 7 and 8 are the elements.
        byte[] file = TaggedFile.Create(
            Mark(0) + "/X Do /Y Do", TaggedFile.E("Document", TaggedFile.E("P", 0), TaggedFile.E("Figure")), string.Empty, string.Empty,
            "/Resources << /XObject << /X 9 0 R /Y 10 0 R >> >>",
            ("<< /Subtype /Form /BBox [0 0 9 9] /StructParents 1 >>", System.Text.Encoding.ASCII.GetBytes(Mark(0))),
            ("<< /Subtype /Form /BBox [0 0 9 9] /StructParent 2 >>", System.Text.Encoding.ASCII.GetBytes(Paint)));
        string text = System.Text.Encoding.Latin1.GetString(file).Replace("/Nums [0 [7 0 R]]", "/Nums [0 [7 0 R] 1 [8 0 R] 2 8 0 R]", System.StringComparison.Ordinal);
        Assert.AreEqual("P<Document Figure<Document Figure<Document", Types(System.Text.Encoding.Latin1.GetBytes(text), out _));
    }

    [TestMethod]
    [DataRow("/A /P", "A", "P")]
    [DataRow("/A /B /B /H3", "A", "H3")]
    [DataRow("/A /B", "A", null)]
    [DataRow("/A /B /B /A", "A", null, 1)]
    [DataRow("/P /P", "P", "P")]
    [DataRow("/P /H1", "P", "H1")]
    [DataRow("/A /B /B /C /C /D /D /E /E /F /F /G /G /I /I /P", "A", "P")]
    [DataRow("/A /B /B /C /C /D /D /E /E /F /F /G /G /I /I /J /J /P", "A", null)]
    public void RoleMaps_AreFollowedEightSteps(string map, string type, string? expected, int damage = 0)
    {
        byte[] file = TaggedFile.Create(Mark(0), TaggedFile.E(type, 0), $"/RoleMap << {map} >>");
        Assert.AreEqual(expected ?? "?", Types(file, out int actual));
        Assert.AreEqual(damage, actual);
    }

    [TestMethod]
    [DataRow("(http://iso.org/pdf2/ssn)", "", "Title", "Title")]
    [DataRow("(http://example.com/own)", "", "Title", null)]
    [DataRow("(http://example.com/own)", "/RoleMapNS << /x /P >>", "x", "P")]
    [DataRow("(http://example.com/own)", "/RoleMapNS << /x [/H1 8 0 R] >>", "x", "H1")]
    [DataRow("(http://example.com/own)", "/RoleMapNS << /x [/y 7 0 R] /y [/x 7 0 R] >>", "x", null)]
    public void Namespaces_HaveRolesOfTheirOwn(string name, string roles, string type, string? expected)
    {
        byte[] file = TaggedFile.Create(
            Mark(0), TaggedFile.E(type, 0) with { Entries = "/NS 7 0 R" }, "/RoleMap << /x /Figure >>", string.Empty, string.Empty,
            ($"<< /Type /Namespace /NS {name} {roles} >>", null), ("<< /Type /Namespace /NS (http://iso.org/pdf2/ssn) >>", null));
        Assert.AreEqual(expected ?? "?", Types(file, out _));
    }

    [TestMethod]
    public void AChainOfParentsThatIsALoop_Ends()
    {
        byte[] file = TaggedFile.Create(Mark(0), TaggedFile.E("Sect", TaggedFile.E("P", 0)));
        string text = System.Text.Encoding.Latin1.GetString(file).Replace("/S /Sect /P 5 0 R", "/S /Sect /P 7 0 R", System.StringComparison.Ordinal);
        Assert.AreEqual("P<Sect", Types(System.Text.Encoding.Latin1.GetBytes(text), out int damage));
        Assert.AreEqual(1, damage);
    }

    [TestMethod]
    public void TheParentTree_IsReadOnceThroughLoops()
    {
        (int Damage, bool First, bool Second, bool None) result = TaggedFile.Read(
            TaggedFile.Create(string.Empty, TaggedFile.E("P"), string.Empty, string.Empty, string.Empty,
                ("<< /Kids [8 0 R 7 0 R 9 0 R] >>", null), ("<< /Nums [0 [null 6 0 R] 1] /Kids [7 0 R] >>", null), ("<< /Nums [4 6 0 R (x) 6 0 R] >>", null)),
            static (document, context) =>
            {
                var tree = ParentTree.Read(document.Store, new PdfReference(7, 0));
                var element = new PdfReference(6, 0);
                return (context.Count("PS3104"), element.Equals(tree.Find(new StructureKey(0, 1))), element.Equals(tree.Find(new StructureKey(4, StructureKey.WholeObject))),
                    tree.Find(new StructureKey(0, 0)) is null && tree.Find(new StructureKey(0, 2)) is null && tree.Find(new StructureKey(1, 0)) is null);
            });
        Assert.AreEqual((2, true, true, true), result);
    }

    [TestMethod]
    public void AnUntaggedDocument_HasNoStructure()
    {
        string text = System.Text.Encoding.Latin1.GetString(TaggedFile.Create(Mark(0), TaggedFile.E("P", 0))).Replace("/Marked true", "/Marked false", System.StringComparison.Ordinal);
        Assert.IsTrue(TaggedFile.Read(System.Text.Encoding.Latin1.GetBytes(text), static (document, _) => document.Structure is null));
    }

    [TestMethod]
    [DataRow("/A << /O /Table /ColSpan 2 >>", 2)]
    [DataRow("/A [<< /O /Layout /ColSpan 9 >> 0 << /O /Table /ColSpan 3 >> 1]", 3)]
    [DataRow("/C /wide", 4)]
    [DataRow("/C [/none /wide] /A << /O /Table /RowSpan 2 >>", 4)]
    [DataRow("/C /wide /A << /O /Table /ColSpan 5 >>", 5)]
    [DataRow("", null)]
    public void Attributes_ComeFromTheElementAndItsClasses(string entries, int? expected)
    {
        byte[] file = TaggedFile.Create(Mark(0), TaggedFile.E("TD", 0) with { Entries = entries }, "/ClassMap << /wide << /O /Table /ColSpan 4 >> >>");
        long? value = TaggedFile.Read(file, static (document, _) =>
            document.Structure!.Find(new ContentInterpreter(document).Interpret(document.Pages.Pages[0]).Marks[0].Scope)!.GetAttribute("Table"u8, "ColSpan"u8, document.Structure.Classes));
        Assert.AreEqual(expected, value);
    }
}

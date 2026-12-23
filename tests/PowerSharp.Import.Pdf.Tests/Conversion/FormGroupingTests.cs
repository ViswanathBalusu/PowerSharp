// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using System.Text;
using PowerSharp.Formats;
using PowerSharp.Import.Pdf.Tests.Fixtures;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Import.Pdf.Tests.Conversion;

/// <summary>Tests of the groups of the shapes of forms (T31.22.03).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMP-303")]
public sealed class FormGroupingTests
{
    private const string Red = "1 0 0 rg 0 0 10 10 re f ";
    private const string Blue = "0 0 1 rg 20 0 10 10 re f ";

    private static (string, byte[]?) Form(string content, string entries = "")
    {
        return ($"<< /Subtype /Form /BBox [0 0 200 100] /Resources << /XObject << /G 6 0 R >> /Font << /F {TaggedFile.Font} >> >> {entries} >>", Encoding.ASCII.GetBytes(content));
    }

    // Groups in parentheses, and the first letters of the names of the shapes.
    private static string Describe(string content, string form, string inner = "", bool isOn = true, string entries = "")
    {
        byte[] file = PdfTestDocument.File(PdfTestDocument.PageObjects(
            Encoding.ASCII.GetBytes(content), $"/XObject << /F 5 0 R /G 6 0 R >> /Font << /F {TaggedFile.Font} >>", Form(form, entries), Form(inner)));
        using var presentation = Presentation.Create();
        PdfImportResult result = PdfImporter.ImportPages(presentation, file, new PdfImportOptions { GroupFormXObjects = isOn });
        string text = string.Concat(result.Slides[0].Shapes.Shapes.Select(Describe));
        ImportedUnitReport unit = result.Report.Units[0];
        Assert.AreEqual(text.Count(char.IsLetter), unit.Shapes + unit.TextBoxes, "Groups do not count.");
        return text;

        static string Describe(Shape shape)
        {
            return shape is GroupShape group ? $"({string.Concat(group.Shapes.Select(Describe))})" : shape.Name[..1];
        }
    }

    [TestMethod]
    [DataRow(true, "R(RR)(RR)R")]
    [DataRow(false, "RRRRRR")]
    public void EachUseOfAForm_IsAGroup(bool isOn, string expected)
    {
        Assert.AreEqual(expected, Describe("0 1 0 rg 100 0 9 9 re f /F Do 1 0 0 1 50 50 cm /F Do 0 1 0 rg 0 20 9 9 re f", Red + Blue, isOn: isOn));
    }

    [TestMethod]
    public void FormsInForms_AreGroupsInGroups()
    {
        Assert.AreEqual("((RR)R)", Describe("/F Do", "/G Do 0 1 0 rg 0 50 9 9 re f", Red + Blue));
        Assert.AreEqual("(RR)", Describe("/F Do", "/G Do", Red + Blue), "The outer form has nothing of its own.");
        Assert.AreEqual("R", Describe("/F Do", Red));
    }

    [TestMethod]
    public void TransparencyGroups_AreForms()
    {
        Assert.AreEqual("(RR)", Describe("/F Do", Red + Blue, entries: "/Group << /S /Transparency >>"));
    }

    [TestMethod]
    public void PathsOfDifferentForms_AreNotJoined()
    {
        Assert.AreEqual("RR", Describe("/F Do 1 0 0 1 50 0 cm /F Do", Red));
        Assert.AreEqual("F", Describe("/F Do 1 0 0 1 50 0 cm /F Do", Red, isOn: false));
    }

    [TestMethod]
    public void TextOfAForm_IsInItsGroup()
    {
        // The page reads the text of the form first, which is at the top.
        const string Low = "BT /F 9 Tf 5 5 Td (low) Tj ET ";
        const string High = "BT /F 9 Tf 5 80 Td (high) Tj ET ";
        Assert.AreEqual("(TR)T", Describe("/F Do " + Low, High + Blue));
        Assert.AreEqual("T(RT)", Describe(Low + "/F Do", Blue + High));
        Assert.AreEqual("T(RR)", Describe("/F Do BT /F 9 Tf 30 80 Td (more) Tj ET", Red + "BT /F 9 Tf 5 80 Td (high ) Tj ET " + Blue), "One line of both.");
    }
}

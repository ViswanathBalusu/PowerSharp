// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.Import.Pdf.Document;
using PowerSharp.Import.Pdf.Syntax;
using PowerSharp.Import.Pdf.Tests.Fixtures;
using PowerSharp.Testing;

namespace PowerSharp.Import.Pdf.Tests.Document;

/// <summary>Tests of <see cref="OptionalContent"/> (T31.06.04). Groups 3, 4 and 5 are the objects of that number.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMP-106")]
public sealed class OptionalContentTests
{
    private static PdfTestDocument Open(string configuration, params string[] objects)
    {
        const string Group = "<< /Type /OCG /Name (G) >>";
        return PdfTestDocument.Open(
        [
            $"<< /Type /Catalog /Pages 2 0 R /OCProperties << /OCGs [3 0 R 4 0 R 5 0 R] /D << {configuration} >> >> >>",
            "<< /Type /Pages /Kids [] >>",
            Group,
            Group,
            Group,
            .. objects,
        ]);
    }

    private static bool Visible(PdfTestDocument document, string membership)
    {
        return document.Document.OptionalContent.IsVisible(document.Context.Parse(membership));
    }

    private static string States(string configuration, params string[] objects)
    {
        using PdfTestDocument document = Open(configuration, objects);
        return string.Concat(Enumerable.Range(3, 3).Select(number => document.Document.OptionalContent.IsVisible(new PdfReference(number, 0)) ? '1' : '0'));
    }

    [TestMethod]
    [DataRow("", "111")]
    [DataRow("/OFF [4 0 R]", "101")]
    [DataRow("/BaseState /ON /ON [4 0 R] /OFF [3 0 R]", "011")]
    [DataRow("/BaseState /OFF", "000")]
    [DataRow("/BaseState /OFF /ON [4 0 R] /OFF [3 0 R]", "010")]
    [DataRow("/BaseState /Unchanged /OFF [5 0 R]", "110")]
    [DataRow("/OFF [3 0 R] /Intent /Design", "111")]
    [DataRow("/OFF [3 0 R] /Intent [/Design /View]", "011")]
    [DataRow("/OFF [3 0 R] /Intent /All", "011")]
    public void Configuration_GivesTheStates(string configuration, string expected)
    {
        Assert.AreEqual(expected, States(configuration));
    }

    [TestMethod]
    public void Usage_ForViewingReplacesTheState()
    {
        // Objects 6 and 7 are groups with a usage; 3 is listed without one.
        const string Applications = "/AS [<< /Event /Print /Category [/View] /OCGs [6 0 R] >> << /Event /View /Category [/Zoom /View] /OCGs [3 0 R 7 0 R 8 0 R] >>]";
        using PdfTestDocument document = Open(
            "/OFF [3 0 R 8 0 R] " + Applications,
            "<< /Type /OCG /Usage << /View << /ViewState /OFF >> >> >>",
            "<< /Type /OCG /Usage << /View << /ViewState /OFF >> >> >>",
            "<< /Type /OCG /Usage << /View << /ViewState /ON >> >> >>");

        Assert.IsFalse(Visible(document, "3 0 R"));
        Assert.IsTrue(Visible(document, "6 0 R"), "The application is for printing.");
        Assert.IsFalse(Visible(document, "7 0 R"));
        Assert.IsTrue(Visible(document, "8 0 R"));
    }

    [TestMethod]
    [DataRow("/AllOn", "1000")]
    [DataRow("/AnyOn", "1110")]
    [DataRow("/AnyOff", "0111")]
    [DataRow("/AllOff", "0001")]
    [DataRow("/Other", "1110")]
    public void Policies_CombineTheGroups(string policy, string expected)
    {
        // 3 and 4 with the states on/on, on/off, off/on and off/off.
        string[] configurations = ["", "/OFF [4 0 R]", "/OFF [3 0 R]", "/OFF [3 0 R 4 0 R]"];
        string actual = string.Concat(configurations.Select(configuration =>
        {
            using PdfTestDocument document = Open(configuration);
            return Visible(document, $"<< /Type /OCMD /OCGs [3 0 R null 4 0 R 99 0 R] /P {policy} >>") ? '1' : '0';
        }));
        Assert.AreEqual(expected, actual);
    }

    [TestMethod]
    public void Memberships_WithoutGroupsAreVisible()
    {
        using PdfTestDocument document = Open("/BaseState /OFF");
        Assert.IsTrue(Visible(document, "<< /Type /OCMD >>"));
        Assert.IsTrue(Visible(document, "<< /Type /OCMD /OCGs [null 99 0 R] /P /AllOn >>"));
        Assert.IsTrue(Visible(document, "99 0 R"));
        Assert.IsTrue(Visible(document, "12"));
        Assert.IsTrue(document.Document.OptionalContent.IsVisible(null));
        Assert.IsFalse(Visible(document, "<< /Type /OCMD /OCGs 3 0 R >>"), "One group may stand alone.");
    }

    [TestMethod]
    [DataRow("[/Not 3 0 R]", true)]
    [DataRow("[/And 4 0 R 5 0 R]", true)]
    [DataRow("[/And 4 0 R 3 0 R 5 0 R]", false)]
    [DataRow("[/Or 3 0 R 4 0 R]", true)]
    [DataRow("[/Or 3 0 R 3 0 R]", false)]
    [DataRow("[/Or [/And 4 0 R [/Not 5 0 R]] [/Not [/Or 3 0 R [/Not 4 0 R]]]]", true)]
    [DataRow("[/And [/Or 3 0 R [/Not 4 0 R]] 4 0 R]", false)]
    public void Expressions_AreEvaluated(string expression, bool expected)
    {
        using PdfTestDocument document = Open("/OFF [3 0 R]");

        // The policy says the opposite and does not count.
        Assert.AreEqual(expected, Visible(document, $"<< /Type /OCMD /OCGs {(expected ? "3 0 R" : "4 0 R")} /VE {expression} >>"));
        Assert.AreEqual(0, document.Count("PS3104"));
    }

    [TestMethod]
    [DataRow("[/Not 3 0 R 4 0 R]")]
    [DataRow("[/Xor 3 0 R 4 0 R]")]
    [DataRow("[/And]")]
    [DataRow("[/Or 4 0 R [/Not]]")]
    [DataRow("[/Not 12]")]
    [DataRow("/And")]
    [DataRow("6 0 R")]
    [DataRow("7 0 R")]
    public void BadExpressions_FallBackToThePolicy(string expression)
    {
        // Object 6 contains itself; object 7 doubles for each level.
        string[] objects = ["[/Not 6 0 R]", .. Enumerable.Range(8, 30).Select(static number => $"[/And {number} 0 R {number} 0 R]"), "3 0 R"];
        using PdfTestDocument document = Open("/OFF [3 0 R]", objects);

        Assert.IsFalse(Visible(document, $"<< /Type /OCMD /OCGs 3 0 R /VE {expression} >>"));
        Assert.AreEqual(1, document.Count("PS3104"));
    }

    [TestMethod]
    public void WithoutProperties_EverythingIsVisible()
    {
        using var document = PdfTestDocument.Open("<< /Type /Catalog /Pages 2 0 R >>", "<< /Type /Pages /Kids [] >>", "<< /Type /OCG >>");
        Assert.IsTrue(Visible(document, "3 0 R"));

        document.Document.OptionalContent.ReportHidden();
        Assert.AreEqual(1, document.Count("PS3116"));
    }
}

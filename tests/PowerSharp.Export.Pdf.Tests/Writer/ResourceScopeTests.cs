// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Text.RegularExpressions;
using PowerSharp.Export.Pdf.Writer;
using PowerSharp.Testing;

namespace PowerSharp.Export.Pdf.Tests.Writer;

/// <summary>
/// Tests of the resource scopes (T27.01.06): short unique names per dictionary, one name per resource, and dictionaries that list exactly
/// the resources that were used and never <c>/ProcSet</c>. Expected texts are written by hand from ISO 32000-2 section 7.8.3 and spec 27
/// FR-PDF-031 and FR-PDF-037.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class ResourceScopeTests
{
    private static string Dictionary(PdfResourceScope scope)
    {
        using MemoryStream memory = new();
        using (CountingOutput output = new(memory))
        {
            PdfValueWriter writer = new(output);
            scope.Write(writer);
            output.Flush();
        }

        return Encoding.ASCII.GetString(memory.ToArray());
    }

    [TestMethod]
    [Requirement("FR-PDF-037")]
    public void Write_ForAScopeThatUsedNothing_WritesAnEmptyDictionary()
    {
        PdfResourceScope scope = new();

        Assert.IsTrue(scope.IsEmpty);
        Assert.AreEqual("<<>>", Dictionary(scope));
    }

    [TestMethod]
    [Requirement("FR-PDF-031")]
    public void Use_ForEveryKind_GivesTheShortPrefixedNamesInFirstUseOrder()
    {
        PdfResourceScope scope = new();

        Assert.AreEqual("F1", scope.Use(PdfResourceKind.Font, 10));
        Assert.AreEqual("F2", scope.Use(PdfResourceKind.Font, 11));
        Assert.AreEqual("Im1", scope.Use(PdfResourceKind.Image, 12));
        Assert.AreEqual("X1", scope.Use(PdfResourceKind.Form, 13));
        Assert.AreEqual("Im2", scope.Use(PdfResourceKind.Image, 14));
        Assert.AreEqual("GS1", scope.Use(PdfResourceKind.ExtGState, 15));
        Assert.AreEqual("Sh1", scope.Use(PdfResourceKind.Shading, 16));
        Assert.AreEqual("P1", scope.Use(PdfResourceKind.Pattern, 17));
        Assert.AreEqual("CS1", scope.Use(PdfResourceKind.ColorSpace, 18));
        Assert.AreEqual("MC1", scope.Use(PdfResourceKind.Properties, 19));
        Assert.AreEqual("MC2", scope.Use(PdfResourceKind.Properties, 20));
        Assert.IsFalse(scope.IsEmpty);
    }

    [TestMethod]
    [Requirement("FR-PDF-031")]
    public void Use_ForTheSameResourceAgain_ReturnsTheSameNameAndListsItOnce()
    {
        PdfResourceScope scope = new();

        string first = scope.Use(PdfResourceKind.Font, 10);
        _ = scope.Use(PdfResourceKind.Font, 11);
        string again = scope.Use(PdfResourceKind.Font, 10);

        Assert.AreEqual("F1", first);
        Assert.AreEqual(first, again);
        Assert.AreEqual(2, scope.GetCount(PdfResourceKind.Font));
        Assert.AreEqual("<</Font<</F1 10 0 R/F2 11 0 R>>>>", Dictionary(scope));
    }

    [TestMethod]
    [Requirement("FR-PDF-031")]
    public void Use_ForManyResourcesOfOneKind_GivesUniqueAsciiNamesThatAreShort()
    {
        PdfResourceScope scope = new();
        HashSet<string> names = [];

        for (int number = 1; number <= 1500; number++)
        {
            string name = scope.Use(PdfResourceKind.Image, 100 + number);
            Assert.IsTrue(names.Add(name), name + " was handed out twice.");
            Assert.IsTrue(Regex.IsMatch(name, "^Im[1-9][0-9]*$"), name);
            Assert.IsLessThanOrEqualTo(6, name.Length);
        }

        Assert.AreEqual("Im1500", scope.Use(PdfResourceKind.Image, 1600));
    }

    [TestMethod]
    [Requirement("FR-PDF-031")]
    public void Use_ForImagesAndForms_KeepsTheNamesInTheSharedXObjectDictionaryUnique()
    {
        PdfResourceScope scope = new();
        HashSet<string> names = [];

        for (int number = 1; number <= 20; number++)
        {
            Assert.IsTrue(names.Add(scope.Use(PdfResourceKind.Image, number)));
            Assert.IsTrue(names.Add(scope.Use(PdfResourceKind.Form, 100 + number)));
        }

        Assert.AreEqual(40, names.Count);
        Assert.AreEqual(1, Regex.Count(Dictionary(scope), "/XObject"), "Images and forms share one /XObject dictionary.");
    }

    [TestMethod]
    [Requirement("FR-PDF-037")]
    public void Write_ListsOnlyTheDictionariesThatWereUsedInTheFixedOrderAndNeverProcSet()
    {
        PdfResourceScope scope = new();
        _ = scope.Use(PdfResourceKind.Properties, 27);
        _ = scope.Use(PdfResourceKind.ColorSpace, 26);
        _ = scope.Use(PdfResourceKind.Pattern, 25);
        _ = scope.Use(PdfResourceKind.Shading, 24);
        _ = scope.Use(PdfResourceKind.ExtGState, 23);
        _ = scope.Use(PdfResourceKind.Form, 22);
        _ = scope.Use(PdfResourceKind.Image, 21);
        _ = scope.Use(PdfResourceKind.Font, 20);

        string text = Dictionary(scope);

        Assert.AreEqual(
            "<</Font<</F1 20 0 R>>/XObject<</X1 22 0 R/Im1 21 0 R>>/ExtGState<</GS1 23 0 R>>/Shading<</Sh1 24 0 R>>"
            + "/Pattern<</P1 25 0 R>>/ColorSpace<</CS1 26 0 R>>/Properties<</MC1 27 0 R>>>>",
            text);
        Assert.DoesNotContain("ProcSet", text);
    }

    [TestMethod]
    [Requirement("FR-PDF-037")]
    public void Write_OnlyForTheKindsUsed_OmitsTheOthers()
    {
        PdfResourceScope scope = new();
        _ = scope.Use(PdfResourceKind.ExtGState, 9);

        Assert.AreEqual("<</ExtGState<</GS1 9 0 R>>>>", Dictionary(scope));
    }

    [TestMethod]
    [Requirement("FR-PDF-037")]
    public void TryGetName_DoesNotListTheResource()
    {
        PdfResourceScope scope = new();
        _ = scope.Use(PdfResourceKind.Font, 10);

        Assert.IsTrue(scope.TryGetName(PdfResourceKind.Font, 10, out string? known));
        Assert.AreEqual("F1", known);
        Assert.IsFalse(scope.TryGetName(PdfResourceKind.Font, 11, out string? unknown));
        Assert.IsNull(unknown);
        Assert.IsFalse(scope.TryGetName(PdfResourceKind.Image, 10, out _), "Object 10 is a font, not an image.");
        Assert.AreEqual("<</Font<</F1 10 0 R>>>>", Dictionary(scope));
    }

    [TestMethod]
    [Requirement("FR-PDF-031")]
    public void Use_ForAnObjectThatIsAlreadyListedUnderAnotherKind_Throws()
    {
        PdfResourceScope scope = new();
        _ = scope.Use(PdfResourceKind.Image, 30);

        Action asForm = () => { _ = scope.Use(PdfResourceKind.Form, 30); };
        Assert.ThrowsExactly<InvalidOperationException>(asForm);
        Assert.AreEqual(0, scope.GetCount(PdfResourceKind.Form));
    }

    [TestMethod]
    [Requirement("FR-PDF-031")]
    public void Use_WithInvalidArguments_Throws()
    {
        PdfResourceScope scope = new();

        Action noObject = () => { _ = scope.Use(PdfResourceKind.Font, 0); };
        Action badKind = () => { _ = scope.Use((PdfResourceKind)99, 5); };
        Action nullWriter = () => scope.Write(null!);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(noObject);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(badKind);
        Assert.ThrowsExactly<ArgumentNullException>(nullWriter);
        Assert.IsTrue(scope.IsEmpty);
    }

    [TestMethod]
    [Requirement("FR-PDF-007")]
    public void Write_ForTheSameUses_GivesTheSameBytes()
    {
        static string Build()
        {
            PdfResourceScope scope = new();
            for (int number = 1; number <= 50; number++)
            {
                _ = scope.Use((PdfResourceKind)(number % 8), 1000 + number);
            }

            return Dictionary(scope);
        }

        Assert.AreEqual(Build(), Build());
    }
}

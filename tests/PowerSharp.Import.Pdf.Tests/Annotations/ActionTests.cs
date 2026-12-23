// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Import.Pdf.Annotations;
using PowerSharp.Import.Pdf.Tests.Fixtures;
using PowerSharp.Testing;

namespace PowerSharp.Import.Pdf.Tests.Annotations;

/// <summary>Tests of <see cref="Actions"/> (T31.14.08).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMP-266")]
public sealed class ActionTests
{
    private static string Ignored(string catalog, int reported, string other = "null")
    {
        using var document = PdfTestDocument.Open($"<< /Type /Catalog /Pages 2 0 R {catalog} >>", "<< /Type /Pages /Kids [] >>", other);
        var actions = new Actions(document.Store);
        actions.IgnoreDocument(document.Document.Open.Catalog);
        Assert.AreEqual(reported, document.Count("PS3121"));
        return string.Join(' ', actions.Ignored);
    }

    [TestMethod]
    [DataRow("JavaScript")]
    [DataRow("Launch")]
    [DataRow("SubmitForm")]
    [DataRow("ResetForm")]
    [DataRow("ImportData")]
    [DataRow("Rendition")]
    [DataRow("GoTo")]
    [DataRow("URI")]
    public void EachKind_IsReported(string kind)
    {
        Assert.AreEqual(kind, Ignored($"/OpenAction << /S /{kind} >> /AA << /WC << /S /{kind} >> /DP << /S /{kind} >> >>", 1));
    }

    [TestMethod]
    public void UnknownKinds_HaveOneName()
    {
        Assert.AreEqual("Unknown", Ignored("/OpenAction << /S /Foo /Next [<< /S /Bar >> << >>] >>", 1));
    }

    [TestMethod]
    public void FollowingActions_AreFoundWithoutALoop()
    {
        Assert.AreEqual("JavaScript Launch URI", Ignored("/OpenAction 3 0 R", 3, "<< /S /Launch /Next [<< /S /URI /Next 3 0 R >> << /S /JavaScript >>] >>"));
    }

    [TestMethod]
    public void Scripts_OfTheDocumentAreActions()
    {
        Assert.AreEqual("JavaScript", Ignored("/Names << /JavaScript << /Names [(a) << /S /JavaScript >>] >> >>", 1));
    }

    [TestMethod]
    public void AViewToOpenWith_IsNotAnAction()
    {
        Assert.AreEqual(string.Empty, Ignored("/OpenAction [3 0 R /Fit]", 0));
    }
}

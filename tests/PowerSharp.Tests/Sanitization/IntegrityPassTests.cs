// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats;
using PowerSharp.Inspection;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Sanitization;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.Objects;
using PowerSharp.Tests.Inspection.Fixtures;
using PowerSharp.Tests.SecurityScanning;

namespace PowerSharp.Tests.Sanitizing;

/// <summary>Tests of what holds for every category on the seeded deck, and of the check of the saved file (T40.14.05).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-402")]
[Requirement("TR-ENH-005")]
public sealed class IntegrityPassTests
{
    /// <summary>Every inspection category that the seeded deck has.</summary>
    public static IEnumerable<object[]> Seeded()
    {
        return Enum.GetValues<InspectionCategory>().Where(static category => category != InspectionCategory.AiContentWithoutDisclosure).Select(static category => new object[] { category });
    }

    [TestMethod]
    [DynamicData(nameof(Seeded))]
    public void ACategory_IsGoneFromTheFile_OrTheResultSaysThatItStays(InspectionCategory category)
    {
        using Presentation deck = SanitizeAssert.Seeded();
        Dictionary<InspectionCategory, long> before = deck.Counts();

        SanitizeResult result = deck.Sanitize(category.GetSanitizeCategory());
        using Presentation loaded = deck.SaveAndLoad();
        Dictionary<InspectionCategory, long> after = loaded.Counts();

        if (category != InspectionCategory.UnusedMedia)
        {
            Assert.IsTrue(before.ContainsKey(category), "The seeded deck has none.");
            Assert.IsNotEmpty(result.Removals);
        }

        Assert.AreEqual(result.NotRemoved.Count > 0, after.ContainsKey(category), string.Join("; ", result.NotRemoved.Select(static item => item.Reason)));
        Assert.IsTrue(result.Removals.All(removal => removal.Category == category.GetSanitizeCategory()));
    }

    [TestMethod]
    [DataRow(InspectionCategory.Comments)]
    [DataRow(InspectionCategory.SpeakerNotes)]
    [DataRow(InspectionCategory.EmbeddedObjects)]
    [DataRow(InspectionCategory.ExternalLinks)]
    [DataRow(InspectionCategory.Macros)]
    [DataRow(InspectionCategory.Thumbnails)]
    [DataRow(InspectionCategory.CustomXmlParts)]
    [DataRow(InspectionCategory.EmbeddedFonts)]
    public void TheOtherCategories_StayAsTheyWere(InspectionCategory category)
    {
        using Presentation deck = SanitizeAssert.Seeded();
        Dictionary<InspectionCategory, long> before = deck.Counts();

        _ = deck.Sanitize(category.GetSanitizeCategory());
        Dictionary<InspectionCategory, long> after = deck.Counts();

        _ = before.Remove(category);
        _ = after.Remove(category);
        CollectionAssert.AreEquivalent(before.ToArray(), after.ToArray());
    }

    [TestMethod]
    public void EveryCategoryAtOnce_LeavesNoSecretInAnyPart()
    {
        using Presentation deck = SanitizeAssert.Seeded();
        SanitizeCategory[] all = [.. Enum.GetValues<SanitizeCategory>()];

        SanitizeResult result = deck.Sanitize(all);
        using Presentation loaded = deck.SaveAndLoad(DocumentFormat.Pptx);

        // The chart is content that people see; its workbook is gone.
        byte[] file = deck.Bytes(DocumentFormat.Pptx);
        Assert.IsFalse(ObjectDecks.PartNames(file).Any(static name => name.Contains("embeddings", StringComparison.Ordinal)));
        foreach (string name in ObjectDecks.PartNames(file).Where(static name => !name.Contains("chart", StringComparison.OrdinalIgnoreCase)))
        {
            Assert.DoesNotContain(SeededDeckBuilder.Secret, System.Text.Encoding.UTF8.GetString(ObjectDecks.Part(file, name)), name);
        }

        Assert.IsNotEmpty(result.Removals);
        Assert.HasCount(1, loaded.Slides);
    }

    [TestMethod]
    public void AFailure_UndoesEverything()
    {
        using Presentation deck = SanitizeAssert.Seeded();
        using Presentation untouched = SanitizeAssert.Seeded();
        using var stop = new CancellationTokenSource();
        stop.Cancel();

        Assert.ThrowsExactly<OperationCanceledException>(() => deck.Sanitize(new SanitizeOptions { Categories = [SanitizeCategory.Comments] }, stop.Token));
        Assert.ThrowsExactly<ArgumentException>(() => deck.Sanitize(new SanitizeOptions()));
        ImportRollback(deck);

        CollectionAssert.AreEquivalent(untouched.Counts().ToArray(), deck.Counts().ToArray());
        CollectionAssert.AreEqual(untouched.Bytes(), deck.Bytes());
    }

    // All categories in a transaction that is rolled back.
    private static void ImportRollback(Presentation deck)
    {
        using var transaction = ImportTransaction.Begin(deck);
        _ = Sanitizer.Run(deck, new SanitizeOptions { Categories = [.. Enum.GetValues<SanitizeCategory>()] }, isDryRun: true, CancellationToken.None);
        transaction.Rollback();
    }

    [TestMethod]
    public void ThePass_FindsWhatIsWrongWithAPackage()
    {
        using Presentation source = ScanDecks.Create();
        byte[] file = ObjectDecks.Edit(
            ObjectDecks.Save(source),
            static slide => slide.Replace("<p:cSld", "<p:cSld xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\" r:id=\"rIdNone\"", StringComparison.Ordinal),
            ObjectDecks.Relationship("rIdGone", ObjectDecks.ImageType, "../media/gone.png"),
            ("ppt/media/lost.png", "image/png", ObjectDecks.Png));
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(DiagnosticsSinks.Null));
        using var package = OpcPackage.Open(new MemoryStream(file), PackageReadOptions.Default, scope);

        List<string> problems = IntegrityPass.FindProblems(package, scope);

        CollectionAssert.AreEquivalent(
            new List<string>
            {
                "the relationship rIdGone of /ppt/slides/slide1.xml leads to no part",
                "nothing leads to the part /ppt/media/lost.png",
                "the part /ppt/slides/slide1.xml names the missing relationship rIdNone",
            },
            problems);
    }
}

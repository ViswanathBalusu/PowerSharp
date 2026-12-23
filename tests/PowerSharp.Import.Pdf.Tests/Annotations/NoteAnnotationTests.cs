// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Linq;
using PowerSharp.Import.Pdf.Tests.Fixtures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Import.Pdf.Tests.Annotations;

/// <summary>Tests of sticky notes that become comments (T31.22.02).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMP-265")]
[Requirement("SR-IMP-023")]
public sealed class NoteAnnotationTests
{
    private static readonly PdfImportOptions s_options = new() { NotesToComments = true };

    // The annotations are the objects from 3.
    private static byte[] File(params string[] annotations)
    {
        string list = string.Join(' ', annotations.Select(static (_, i) => $"{3 + i} 0 R"));
        return PdfPagesFile.Create(string.Empty, [(string.Empty, $"/Annots [{list}]")], [.. annotations.Select(static text => ($"<< {text} >>", (byte[]?)null))]);
    }

    private static string Describe(Slide slide)
    {
        return string.Join('|', slide.Comments.Where(static comment => comment.Parent is null)
            .Select(static comment => $"{comment.Author.Name}:{comment.Text}" + string.Concat(comment.Replies.Select(static reply => $">{reply.Author.Name}:{reply.Text}"))));
    }

    [TestMethod]
    public void ANote_HasItsAuthorTimeTextAndPlace()
    {
        using var presentation = Presentation.Create();
        byte[] file = File("/Subtype /Text /T (Ann Lee) /M (D:20260102030405+01'00') /Contents (look\\rhere) /Rect [20 60 40 80]");
        Comment comment = PdfImporter.ImportPages(presentation, file, s_options).Slides[0].Comments.Single();
        Assert.AreEqual(("Ann Lee", "AL", "look\nhere"), (comment.Author.Name, comment.Author.Initials, comment.Text));
        Assert.AreEqual(new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.FromHours(1)).UtcDateTime, comment.Created!.Value.UtcDateTime);
        Assert.AreEqual(new Point2D(Length.FromPoints(20), Length.FromPoints(20)), comment.Position);
        Assert.AreEqual(CommentStorage.Modern, comment.Storage);

        using var saved = new MemoryStream();
        presentation.Save(saved, DocumentFormat.Pptx);
        saved.Position = 0;
        using var loaded = Presentation.Load(saved);
        Assert.AreEqual("Ann Lee:look\nhere", Describe(loaded.Slides[0]));
    }

    [TestMethod]
    public void WithoutTheOption_ThereAreNoComments()
    {
        using var presentation = Presentation.Create();
        Assert.IsEmpty(PdfImporter.ImportPages(presentation, File("/Subtype /Text /Contents (a)")).Slides[0].Comments);
    }

    [TestMethod]
    public void ChainsOfReplies_AreOneThread()
    {
        using var presentation = Presentation.Create();
        byte[] file = File(
            "/Subtype /Text /T (B) /Contents (second) /IRT 4 0 R /F 2", "/Subtype /Text /T (B) /Contents (first) /IRT 5 0 R /F 2", "/Subtype /Text /T (A) /Contents (note)",
            "/Subtype /Text /T (C) /Contents (grouped) /IRT 5 0 R /RT /Group", "/Subtype /Text /T (D) /Contents (Accepted) /StateModel (Review) /State (Accepted) /IRT 5 0 R");
        Assert.AreEqual("A:note>B:second>B:first|C:grouped", Describe(PdfImporter.ImportPages(presentation, file, s_options).Slides[0]));
        Assert.HasCount(3, presentation.CommentAuthors);
    }

    [TestMethod]
    public void HiddenAndEmptyNotesAndOtherKinds_AreLeftOut()
    {
        using var presentation = Presentation.Create();
        byte[] file = File("/Subtype /Text /Contents (hidden) /F 2", "/Subtype /Text", "/Subtype /Highlight /Contents (other)", "/Subtype /Text /Contents (kept)");
        Assert.AreEqual("Unknown:kept", Describe(PdfImporter.ImportPages(presentation, file, s_options).Slides[0]));
    }

    [TestMethod]
    [Requirement("FR-IMP-503")]
    public void RepliesInALoop_EndIt()
    {
        using var presentation = Presentation.Create();
        PdfImportResult result = PdfImporter.ImportPages(
            presentation, File("/Subtype /Text /Contents (a) /IRT 4 0 R", "/Subtype /Text /Contents (b) /IRT 3 0 R", "/Subtype /Text /Contents (c) /IRT 5 0 R"), s_options);
        Assert.AreEqual("Unknown:a>Unknown:b|Unknown:c", Describe(result.Slides[0]));
        Assert.AreEqual(2, result.Report.DiagnosticCounts["PS3104"]);
    }

    [TestMethod]
    [DataRow(true, 0)]
    [DataRow(false, 1)]
    public void TheIcon_IsNotDrawnBesideTheComment(bool isOn, int shapes)
    {
        byte[] file = PdfPagesFile.Create(
            string.Empty, [(string.Empty, "/Annots [3 0 R]")], ("<< /Subtype /Text /Contents (a) /F 4 /Rect [10 10 30 30] /AP << /N 4 0 R >> >>", null),
            ("<< /Subtype /Form /BBox [0 0 20 20] >>", "1 0 0 rg 0 0 20 20 re f"u8.ToArray()));
        using var presentation = Presentation.Create();
        Assert.HasCount(shapes, PdfImporter.ImportPages(presentation, file, new PdfImportOptions { NotesToComments = isOn }).Slides[0].Shapes.Shapes);
    }
}

// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats.Odf;
using PowerSharp.Formats.Odf.Review;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Odf.Review;

/// <summary>Tests of <see cref="OdfCommentReader"/> (T23.13.03). The names are invented.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ODP-323")]
[Requirement("SR-ODP-006")]
public sealed class OdfCommentReaderTests
{
    private static string Annotation(string text, string author = "Ada Example", string initials = "AE", string date = "2026-03-14T10:30:05", string attributes = "", string element = "office:annotation")
    {
        return "<" + element + " svg:x=\"1.25cm\" svg:y=\"2cm\" " + attributes + "><dc:creator>" + author + "</dc:creator><meta:creator-initials>" + initials + "</meta:creator-initials><dc:date>"
            + date + "</dc:date>" + text + "</" + element + ">";
    }

    [TestMethod]
    [DataRow("office:annotation")]
    [DataRow("officeooo:annotation")]
    public void Read_BothElements_GiveTheSameComment(string element)
    {
        using var run = new OdfReadRun();
        Slide slide = run.ReadShapes(Annotation("<text:p>First remark</text:p><text:p>with <text:span>two</text:span> lines</text:p>", element: element));
        Comment comment = slide.Comments.Single();
        Assert.AreEqual("Ada Example", comment.Author.Name);
        Assert.AreEqual("AE", comment.Author.Initials);
        Assert.AreEqual("First remark\nwith two lines", comment.Text);
        Assert.AreEqual(new DateTimeOffset(2026, 3, 14, 10, 30, 5, TimeSpan.Zero), comment.Created);
        Assert.AreEqual(OdfReadRun.Cm(1.25), comment.Position!.Value.X.Emu);
        Assert.AreEqual(OdfReadRun.Cm(2), comment.Position.Value.Y.Emu);
        Assert.AreEqual(CommentStatus.Active, comment.Status);
        Assert.AreEqual(0, run.Count("PS2305"));
    }

    [TestMethod]
    public void Read_ExtensionElementWithoutExtensions_IsPreserved()
    {
        using var run = new OdfReadRun(new OdpLoadOptions { ReadExtensions = false });
        Slide slide = run.ReadShapes(Annotation("<text:p>x</text:p>", element: "officeooo:annotation"));
        Assert.IsEmpty(slide.Comments);
        Assert.IsTrue(slide.Preserved.Any(static p => p.LocalName == "annotation"));
    }

    [TestMethod]
    [DataRow("2026-03-14T10:30:05+02:00", 2)]
    [DataRow("2026-03-14T10:30:05Z", 0)]
    public void Read_DateWithAnOffset_KeepsIt(string date, int hours)
    {
        using var run = new OdfReadRun();
        Comment comment = run.ReadShapes(Annotation("<text:p>x</text:p>", date: date)).Comments.Single();
        Assert.AreEqual(TimeSpan.FromHours(hours), comment.Created!.Value.Offset);
        Assert.AreEqual(10, comment.Created.Value.Hour);
    }

    [TestMethod]
    [DataRow("0000-00-00T00:00:00", 0)]
    [DataRow("yesterday", 1)]
    public void Read_NoDate_IsNoDate(string date, int reports)
    {
        using var run = new OdfReadRun();
        Assert.IsNull(run.ReadShapes(Annotation("<text:p>x</text:p>", date: date)).Comments.Single().Created);
        Assert.AreEqual(reports, run.Count("PS2308"));
    }

    [TestMethod]
    public void Read_SenderInitials_AreInitials()
    {
        using var run = new OdfReadRun();
        Slide slide = run.ReadShapes("<office:annotation><dc:creator>Ben Sample</dc:creator><loext:sender-initials>BS</loext:sender-initials></office:annotation>");
        Comment comment = slide.Comments.Single();
        Assert.AreEqual("BS", comment.Author.Initials);
        Assert.AreEqual(string.Empty, comment.Text);
        Assert.IsNull(comment.Position);
    }

    [TestMethod]
    public void Read_SeveralComments_ShareTheirAuthors()
    {
        using var run = new OdfReadRun();
        Slide slide = run.ReadShapes(Annotation("<text:p>1</text:p>") + Annotation("<text:p>2</text:p>", "Ben Sample", "BS") + Annotation("<text:p>3</text:p>") + Annotation("<text:p>4</text:p>", initials: "A"));
        Assert.AreEqual("1|2|3|4", string.Join('|', slide.Comments.Select(static c => c.Text)));
        Assert.AreEqual("Ada Example AE|Ben Sample BS|Ada Example A", string.Join('|', run.Presentation.CommentAuthors.Select(static a => a.Name + " " + a.Initials)));
        Assert.AreSame(slide.Comments[0].Author, slide.Comments[2].Author);
    }

    [TestMethod]
    public void Read_ReplyChain_IsOneThread()
    {
        using var run = new OdfReadRun();
        Slide slide = run.ReadShapes(
            Annotation("<text:p>second answer</text:p>", "Cy Test", "CT", attributes: "loext:parent-name=\"n2\"")
            + Annotation("<text:p>question</text:p>", attributes: "office:name=\"n1\" loext:resolved=\"true\"")
            + Annotation("<text:p>answer</text:p>", "Ben Sample", "BS", attributes: "office:name=\"n2\" loext:parent-name=\"n1\""));
        Comment thread = slide.Comments.Single();
        Assert.AreEqual("question", thread.Text);
        Assert.AreEqual(CommentStatus.Resolved, thread.Status);
        Assert.AreEqual("second answer|answer", string.Join('|', thread.Replies.Select(static r => r.Text)));
        Assert.AreEqual(0, run.Count("PS2306"));
    }

    [TestMethod]
    [DataRow("loext:parent-name=\"gone\"", "office:name=\"b\"")]
    [DataRow("office:name=\"a\" loext:parent-name=\"b\"", "office:name=\"b\" loext:parent-name=\"a\"")]
    public void Read_MissingParentOrCircle_KeepsTheCommentsAndReportsPS2306(string first, string second)
    {
        using var run = new OdfReadRun();
        Slide slide = run.ReadShapes(Annotation("<text:p>1</text:p>", attributes: first) + Annotation("<text:p>2</text:p>", attributes: second));
        Assert.AreEqual("1|2", string.Join('|', slide.Comments.Select(static c => c.Text)));
        Assert.IsGreaterThan(0, run.Count("PS2306"));
    }

    [TestMethod]
    public void Read_UnmappedContent_IsPreservedWithTheComment()
    {
        using var run = new OdfReadRun();
        Slide slide = run.ReadShapes(Annotation("<text:p>x</text:p><meta:date-string>May</meta:date-string>", attributes: "svg:width=\"1cm\""));
        Assert.AreEqual("width|date-string", string.Join('|', slide.Comments[0].Preserved.Select(static p => p.LocalName)));
    }

    [TestMethod]
    public void Read_MoreCommentsThanTheLimit_Throws()
    {
        using var run = new OdfReadRun(limits: ResourceLimits.Server with { MaxCommentsPerSlide = 1 });
        _ = Assert.ThrowsExactly<ResourceLimitExceededException>(() => run.ReadShapes(Annotation("<text:p>1</text:p>") + Annotation("<text:p>2</text:p>")));
    }
}

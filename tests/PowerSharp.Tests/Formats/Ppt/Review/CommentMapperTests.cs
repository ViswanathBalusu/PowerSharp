// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Ppt.Document;
using PowerSharp.Tests.Formats.Ppt.Text;
using D = PowerSharp.Tests.Formats.Ppt.Slides.PptDeck;

namespace PowerSharp.Tests.Formats.Ppt.Review;

/// <summary>The comments of a .ppt file (T22.16.01, FR-PPT-252), read from records written byte by byte. The authors are invented.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PPT-252")]
public sealed class CommentMapperTests
{
    private const ushort CStringType = 0x0FBA;

    // The SYSTEMTIME of Wednesday, 4 March 2026, 14:25:36.789.
    private static readonly int[] s_time = [2026, 3, 3, 4, 14, 25, 36, 789];

    private static byte[] Comment(string author, string initials, string text, uint index, int x, int y, int[]? time = null)
    {
        byte[] atom = new ByteWriter().U32(index).U16(time ?? s_time).U32((uint)x, (uint)y).ToArray();
        return PptRecords.Container(
            0x2EE0, 0, PptRecords.CString(0, author), PptRecords.CString(1, text), PptRecords.CString(2, initials), PptRecords.Atom(0x2EE1, atom));
    }

    private static byte[] AuthorIndex(string author, uint color, uint seed)
    {
        return PptRecords.Container(0x2EE4, 0, PptRecords.CString(0, author), PptRecords.Atom(0x2EE5, PptRecords.U32(color, seed)));
    }

    private static void AddSlide(D deck, uint id, params byte[][] comments)
    {
        deck.AddSlide(id, D.SlideAtom(7, D.MasterId, 7), null, D.Drawing(), ProgTags.Extension("___PPT10", comments));
    }

    [TestMethod]
    public void TwoAuthorsWithThreeComments_KeepTimesPlacesAndTexts()
    {
        var deck = new D();
        deck.DocumentRecords.Add(ProgTags.Extension("___PPT10", AuthorIndex("Ada Example", 3, 2), AuthorIndex("Ben Sample", 5, 1)));
        AddSlide(deck, 256, Comment("Ada Example", "AE", "First\rsecond line", 1, 576, 1152), Comment("Ben Sample", "BS", "Answer ä€", 1, 0, -576));
        AddSlide(deck, 257, Comment("Ada Example", "AE", "Third", 2, 10, 20));

        Presentation presentation = deck.Load();

        Assert.HasCount(2, presentation.CommentAuthors);
        CommentAuthor ada = presentation.CommentAuthors[0];
        Assert.AreEqual(("Ada Example", "AE", 3), (ada.Name, ada.Initials, ada.ColorIndex));
        Assert.AreEqual(("Ben Sample", 5), (presentation.CommentAuthors[1].Name, presentation.CommentAuthors[1].ColorIndex));
        Comment first = presentation.Slides[0].Comments[0];
        Assert.AreSame(ada, first.Author);
        Assert.AreEqual("First\nsecond line", first.Text);
        Assert.AreEqual(new DateTime(2026, 3, 4, 14, 25, 36, 789), first.Created!.Value.DateTime, "The time is not converted.");
        Assert.AreEqual(TimeSpan.Zero, first.Created.Value.Offset);
        Assert.AreEqual(new Point2D(new(914400), new(1828800)), first.Position);
        Assert.AreEqual("Answer ä€", presentation.Slides[0].Comments[1].Text);
        Assert.AreEqual(new Point2D(new(0), new(-914400)), presentation.Slides[0].Comments[1].Position);
        Assert.AreSame(ada, presentation.Slides[1].Comments.Single().Author);
    }

    [TestMethod]
    public void SameNameWithOtherInitials_IsAnotherAuthor()
    {
        var deck = new D();
        AddSlide(deck, 256, Comment("Ada Example", "AE", "a", 1, 0, 0), Comment("Ada Example", "X", "b", 1, 0, 0));

        Assert.HasCount(2, deck.Load().CommentAuthors);
    }

    [TestMethod]
    public void LongText_IsReadToTheLimitOfTheFormat()
    {
        string text = new('x', 32_000);
        var deck = new D();
        AddSlide(deck, 256, Comment("Ada Example", "AE", text, 1, 0, 0), Comment("Ada Example", "AE", text + "y", 2, 0, 0));

        SlideCommentCollection comments = deck.Load().Slides[0].Comments;

        Assert.AreEqual(text, comments[0].Text);
        Assert.AreEqual(text, comments[1].Text);
        CollectionAssert.Contains(deck.Codes, "PS2204");
    }

    [TestMethod]
    [DataRow(2026, 2, 30)]
    [DataRow(0, 1, 1)]
    [DataRow(65535, 13, 65535)]
    public void ImpossibleTime_IsLeftOut(int year, int month, int day)
    {
        var deck = new D();
        AddSlide(deck, 256, Comment("Ada Example", "AE", "a", 1, 0, 0, [year, month, 0, day, 0, 0, 0, 0]));

        Assert.IsNull(deck.Load().Slides[0].Comments.Single().Created);
    }

    [TestMethod]
    public void ShortAtomAndRepeatedIndexes_KeepTheComments()
    {
        byte[] damaged = PptRecords.Container(
            0x2EE0, 0, PptRecords.Atom(CStringType, Encoding.Unicode.GetBytes("Ada Example")), PptRecords.CString(1, "text"), PptRecords.Atom(0x2EE1, [1, 2, 3]));
        var deck = new D();
        AddSlide(deck, 256, damaged, Comment("Ben Sample", "BS", "a", 1, 0, 0), Comment("Ben Sample", "BS", "b", 1, 0, 0));

        SlideCommentCollection comments = deck.Load().Slides[0].Comments;

        Assert.AreEqual("text,a,b", string.Join(',', comments.Select(static c => c.Text)));
        Assert.IsNull(comments[0].Position);
        CollectionAssert.Contains(deck.Codes, "PS2204");
    }

    [TestMethod]
    public void RealDeck_HasTheCommentsOfThePowerPointConversion()
    {
        using Presentation actual = PptCorpus.Load("ppt-review");
        using Presentation expected = PptCorpus.Load("ppt-review-converted");

        // PowerPoint replaces the names of the authors in the PPTX file, because the deck removes personal information.
        string[] left = [.. actual.Slides.SelectMany(static s => s.Comments).Select(static c => $"{c.Created:O} {c.Position} {c.Text}")];

        CollectionAssert.AreEqual(expected.Slides.SelectMany(static s => s.Comments).Select(static c => $"{c.Created:O} {c.Position} {c.Text}").ToArray(), left);
        Assert.HasCount(3, left);
        Assert.AreEqual("Ada Example,Ben Sample", string.Join(',', actual.CommentAuthors.Select(static a => a.Name)));
    }
}

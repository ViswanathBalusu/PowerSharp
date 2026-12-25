// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Text.RegularExpressions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Export.Pdf.Tests.Navigation;

/// <summary>T27.19.05: slide comments as Text annotations.</summary>
[TestClass]
public sealed class CommentAnnotationWriterTests
{
    [TestMethod]
    [Requirement("FR-PDF-405")]
    [DataRow(CommentStorage.Legacy)]
    [DataRow(CommentStorage.Modern)]
    public void CommentsAsAnnotations_WriteOneTextAnnotationWithItsReplies(CommentStorage storage)
    {
        string text = Export(storage, TestDeck.Plain);

        Assert.AreEqual(1, Regex.Count(text, "/Subtype\\s*/Text\\b"));
        Assert.Contains("/T(Ada)", text);
        // A text with line breaks is written in UTF-16.
        Assert.Contains("/Contents(\\376\\377\\000C\\000h", text);
        Assert.Contains("\\000B\\000e\\000n\\000:", text);
        Assert.Contains("/M(D:20260314", text);
        Assert.Contains("/Name/Comment", text);
        Assert.Contains("/F 4", text);
        Assert.Contains("/AP<<", text);
    }

    [TestMethod]
    public void CommentsAsAnnotations_Tagged_HaveAnAnnotElement()
    {
        PdfExportOptions options = TestDeck.Plain with
        {
            Compliance = PdfCompliance.PdfUa1,
            Metadata = new PdfMetadataOptions { Title = "Title", Language = "en-US" },
        };

        string text = Export(CommentStorage.Modern, options);

        Assert.Contains("/S/Annot", text);
        Assert.Contains("/StructParent ", text);
    }

    [TestMethod]
    public void WithoutTheOption_ThereAreNoAnnotations()
    {
        string text = Export(CommentStorage.Modern, TestDeck.Plain, annotate: false);

        Assert.DoesNotContain("/Annot", text);
    }

    private static string Export(CommentStorage storage, PdfExportOptions options, bool annotate = true)
    {
        using Presentation deck = TestDeck.Create(1);
        foreach (Shape shape in deck.Slides[0].Shapes.Descendants())
        {
            shape.AltText ??= "A shape";
        }

        CommentAuthor ada = deck.CommentAuthors.Add("Ada", "A");
        CommentAuthor ben = deck.CommentAuthors.Add("Ben", "B");
        var created = new DateTimeOffset(2026, 3, 14, 9, 30, 0, TimeSpan.Zero);
        Comment comment = deck.Slides[0].Comments.Add(ada, "Check this number", new CommentOptions { Storage = storage, Created = created, Position = new Point2D(Length.FromPoints(100), Length.FromPoints(50)) });
        _ = comment.AddReply(ben, "Done", created);
        using var output = new MemoryStream();
        _ = deck.SaveAsPdf(output, options with { Navigation = options.Navigation with { CommentsAsAnnotations = annotate } });
        return TestDeck.ExportedPdfText(output.ToArray());
    }
}

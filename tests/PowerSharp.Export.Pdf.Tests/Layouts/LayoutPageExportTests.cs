// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Testing;
using PowerSharp.Rendering;

namespace PowerSharp.Export.Pdf.Tests.Layouts;

/// <summary>T27.19.01: notes, handout and comment pages in a PDF.</summary>
[TestClass]
public sealed partial class LayoutPageExportTests
{
    [TestMethod]
    [Requirement("FR-PDF-400")]
    public void SaveAsPdf_NotesPages_HaveTheNotesPageSizeOnePerSlide()
    {
        string text = Export(new NotesPageLayout(), 3);

        CollectionAssert.AreEqual(Enumerable.Repeat("540 720", 3).ToArray(), Sizes(text));
    }

    [TestMethod]
    [Requirement("FR-PDF-400")]
    [DataRow(HandoutKind.One, 10)]
    [DataRow(HandoutKind.Two, 5)]
    [DataRow(HandoutKind.Three, 4)]
    [DataRow(HandoutKind.FourHorizontal, 3)]
    [DataRow(HandoutKind.FourVertical, 3)]
    [DataRow(HandoutKind.SixHorizontal, 2)]
    [DataRow(HandoutKind.SixVertical, 2)]
    [DataRow(HandoutKind.NineHorizontal, 2)]
    public void SaveAsPdf_Handout_FillsItsPagesInOrder(HandoutKind kind, int pages)
    {
        string text = Export(new HandoutPageLayout { Kind = kind }, 10);

        CollectionAssert.AreEqual(Enumerable.Repeat("540 720", pages).ToArray(), Sizes(text));
        Assert.Contains("/Alt(Slide 10)", text);
        Assert.IsLessThan(text.IndexOf("/Alt(Slide 10)", System.StringComparison.Ordinal), text.IndexOf("/Alt(Slide 1)", System.StringComparison.Ordinal));
    }

    [TestMethod]
    [Requirement("FR-PDF-400")]
    [DataRow(CommentsPlacement.Bottom)]
    [DataRow(CommentsPlacement.Right)]
    public void SaveAsPdf_SlidesWithComments_UseThePageSizeOfTheScene(CommentsPlacement placement)
    {
        string text = Export(new SlidePageLayout { Comments = placement }, 2);
        string plain = Export(new SlidePageLayout(), 2);

        Assert.HasCount(2, Sizes(text));
        CollectionAssert.AreNotEqual(Sizes(plain), Sizes(text));
    }

    [GeneratedRegex(@"/MediaBox\s*\[\s*0 0 ([\d.]+ [\d.]+)\s*\]")]
    private static partial Regex MediaBox();

    private static string[] Sizes(string text)
    {
        return [.. MediaBox().Matches(text).Select(static match => match.Groups[1].Value)];
    }

    private static string Export(PageLayoutOptions layout, int slides)
    {
        using Presentation deck = TestDeck.Create(slides);
        CommentAuthor author = deck.CommentAuthors.Add("Ada", "A");
        _ = deck.Slides[0].Comments.Add(author, "A comment");
        deck.Slides[0].EnsureNotes().Text = string.Create(CultureInfo.InvariantCulture, $"Notes of {slides} slides");
        using var output = new MemoryStream();
        _ = deck.SaveAsPdf(output, TestDeck.Plain with { Layout = layout });
        return TestDeck.ExportedPdfText(output.ToArray());
    }
}

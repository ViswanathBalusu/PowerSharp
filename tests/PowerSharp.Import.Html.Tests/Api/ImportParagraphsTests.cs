// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats;
using PowerSharp.Import.Html.Tests.Conversion;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.RichText;
using PowerSharp.Testing;

namespace PowerSharp.Import.Html.Tests.Api;

/// <summary>Tests of <see cref="HtmlImporter"/> with a text body as target (T31.25.06, FR-IMP-380, FR-IMP-381).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMP-380")]
public sealed class ImportParagraphsTests
{
    private static HtmlDeck With(params string[] texts)
    {
        var deck = new HtmlDeck();
        for (int i = 0; i < texts.Length; i++)
        {
            _ = deck.Body.InsertParagraph(i, texts[i]);
        }

        if (texts.Length > 0)
        {
            deck.Body.RemoveParagraphAt(texts.Length);
        }

        return deck;
    }

    [TestMethod]
    [DataRow(HtmlInsertMode.Append, 0, "x|y|a|b")]
    [DataRow(HtmlInsertMode.Replace, 0, "a|b")]
    [DataRow(HtmlInsertMode.InsertAt, 0, "a|b|x|y")]
    [DataRow(HtmlInsertMode.InsertAt, 1, "x|a|b|y")]
    [DataRow(HtmlInsertMode.InsertAt, 2, "x|y|a|b")]
    public void Paragraphs_GoWhereTheOptionsSay(HtmlInsertMode mode, int index, string expected)
    {
        using HtmlDeck deck = With("x", "y");
        IReadOnlyList<Paragraph> made = deck.Import("<p>a<p>b", new HtmlImportOptions { Insert = mode, InsertAtParagraph = index });
        Assert.AreEqual(expected, HtmlDeck.Texts(deck.Body.Paragraphs));
        Assert.AreEqual("a|b", HtmlDeck.Texts(made));
        Assert.IsTrue(made.All(paragraph => deck.Body.Paragraphs.Contains(paragraph)));
    }

    [TestMethod]
    [DataRow(HtmlInsertMode.Append)]
    [DataRow(HtmlInsertMode.InsertAt)]
    [DataRow(HtmlInsertMode.Replace)]
    [Requirement("FR-IMP-381")]
    public void ALoneEmptyParagraph_IsReplaced(HtmlInsertMode mode)
    {
        using var deck = new HtmlDeck();
        _ = deck.Import("<p>a", new HtmlImportOptions { Insert = mode });
        Assert.AreEqual("a", HtmlDeck.Texts(deck.Body.Paragraphs));
    }

    [TestMethod]
    [DataRow(-1)]
    [DataRow(3)]
    public void AnIndexOutsideTheParagraphs_IsAnError(int index)
    {
        using HtmlDeck deck = With("x", "y");
        long version = deck.Presentation.Version;
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => deck.Import("a", new HtmlImportOptions { Insert = HtmlInsertMode.InsertAt, InsertAtParagraph = index }));
        Assert.AreEqual(version, deck.Presentation.Version);
    }

    [TestMethod]
    public void NoContent_AddsNothing()
    {
        using HtmlDeck deck = With("x", "y");
        Assert.HasCount(0, deck.Import("<!-- -->"));
        Assert.AreEqual("x|y", HtmlDeck.Texts(deck.Body.Paragraphs));
        Assert.HasCount(0, deck.Import(string.Empty, new HtmlImportOptions { Insert = HtmlInsertMode.Replace }));
        Assert.AreEqual(string.Empty, HtmlDeck.Texts(deck.Body.Paragraphs));
        Assert.HasCount(1, deck.Body.Paragraphs);
    }

    [TestMethod]
    [Requirement("FR-IMP-340")]
    public void ReadersAndStreams_GiveTheSame()
    {
        const string Html = "<meta charset=windows-1252><p>gr\u00F6\u00DFer";
        using HtmlDeck deck = With("x");
        Assert.AreEqual("gr\u00F6\u00DFer", HtmlDeck.Texts(HtmlImporter.ImportParagraphs(deck.Body, new StringReader(Html)).Paragraphs));
        Assert.AreEqual("gr\u00F6\u00DFer", HtmlDeck.Texts(HtmlImporter.ImportParagraphs(deck.Body, new MemoryStream(System.Text.Encoding.Latin1.GetBytes(Html))).Paragraphs));
        Assert.AreEqual("gr\u00F6\u00DFer", HtmlDeck.Texts(HtmlImporter.ImportParagraphs(deck.Body, new MemoryStream([0xEF, 0xBB, 0xBF, .. System.Text.Encoding.UTF8.GetBytes(Html)])).Paragraphs));
        Assert.AreEqual("\u00F6", HtmlDeck.Texts(HtmlImporter.ImportParagraphs(deck.Body, new MemoryStream([0xF6]), new HtmlImportOptions { FallbackEncoding = "windows-1252" }).Paragraphs));
        Assert.AreEqual("x|gr\u00F6\u00DFer|gr\u00F6\u00DFer|gr\u00F6\u00DFer|\u00F6", HtmlDeck.Texts(deck.Body.Paragraphs));
    }

    [TestMethod]
    [Requirement("TR-IMP-016")]
    public void EndlessSources_StopAtTheLimit()
    {
        using HtmlDeck deck = With("x");
        var options = new HtmlImportOptions { Limits = new HtmlImportLimits { MaxInputChars = 100_000 } };
        using var stream = new Endless();
        using var reader = new StreamReader(new Endless());
        Assert.ThrowsExactly<ResourceLimitExceededException>(() => HtmlImporter.ImportParagraphs(deck.Body, stream, options));
        Assert.ThrowsExactly<ResourceLimitExceededException>(() => HtmlImporter.ImportParagraphs(deck.Body, reader, options));
        Assert.IsLessThan(2_000_000L, stream.Count);
        Assert.AreEqual("x", HtmlDeck.Texts(deck.Body.Paragraphs));
    }

    [TestMethod]
    public void Report_HasTheDocumentAndTheDiagnostics()
    {
        using HtmlDeck deck = With("x");
        ImportReport report = HtmlImporter.ImportParagraphs(deck.Body, "<p>a<img src=x><img src=y>").Report;
        Assert.AreEqual(ImportSourceKind.Html, report.Source);
        Assert.AreEqual("document", report.Units.Single().Unit);
        Assert.Contains("PS3136", report.ToJson());
    }

    [TestMethod]
    public void Import_IsOneChangeSet()
    {
        using var presentation = Presentation.Create(new CreateOptions { EnableHistory = true });
        TextBody body = presentation.Slides.Add(presentation.Layouts[0]).Shapes.Shapes.AddTextBox(new PowerSharp.Primitives.Geometry.Rect2D(default, default, Length.FromPoints(400), Length.FromPoints(300))).TextBody!;
        int before = presentation.History!.ChangeSets.Count;
        _ = HtmlImporter.ImportParagraphs(body, string.Concat(Enumerable.Repeat("<p>a<b>b</b>", 50)));
        Assert.HasCount(before + 1, presentation.History.ChangeSets);
    }

    [TestMethod]
    [Requirement("FR-IMP-003")]
    public void Cancellation_ChangesNothing()
    {
        using HtmlDeck deck = With("x");
        using var source = new CancellationTokenSource();
        source.Cancel();
        Assert.ThrowsExactly<OperationCanceledException>(() => HtmlImporter.ImportParagraphs(deck.Body, "<p>a", null, source.Token));
        Assert.AreEqual("x", HtmlDeck.Texts(deck.Body.Paragraphs));
    }

    [TestMethod]
    public void Options_AreChecked()
    {
        using HtmlDeck deck = With("x");
        HtmlImportOptions[] wrong =
        [
            new() { Insert = (HtmlInsertMode)9 },
            new() { Images = (HtmlImagePolicy)9 },
            new() { BaseUri = new Uri("a", UriKind.Relative) },
            new() { BaseFontSize = Length.Zero },
            new() { AllowedUrlSchemes = ["a b"] },
            new() { Limits = null! },
        ];
        foreach (HtmlImportOptions options in wrong)
        {
            Assert.ThrowsExactly<ArgumentException>(() => HtmlImporter.ImportParagraphs(deck.Body, "a", options), options.ToString());
        }

        Assert.ThrowsExactly<ArgumentNullException>(() => HtmlImporter.ImportParagraphs(null!, "a"));
        Assert.ThrowsExactly<ArgumentNullException>(() => HtmlImporter.ImportParagraphs(deck.Body, (string)null!));
    }

    private sealed class Endless : Stream
    {
        internal long Count { get; private set; }

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        public override int Read(byte[] buffer, int offset, int count)
        {
            Array.Fill(buffer, (byte)'a', offset, count);
            Count += count;
            return count;
        }

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin)
        {
            throw new NotSupportedException();
        }

        public override void SetLength(long value)
        {
            throw new NotSupportedException();
        }

        public override void Write(byte[] buffer, int offset, int count)
        {
            throw new NotSupportedException();
        }
    }
}

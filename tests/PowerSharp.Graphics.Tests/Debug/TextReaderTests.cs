// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using PowerSharp.Graphics.Debug;
using PowerSharp.Graphics.Testing;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Limits;
using PowerSharp.Testing;

namespace PowerSharp.Graphics.Tests.Debug;

// DisplayListTextReader (T03.09.03, FR-DLS-092): the example of docs/formats/psdl-text.md and the committed every-command text read and
// written again unchanged, the leniency of section 7, the errors with their line and column, and damaged text.
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DLS-092")]
public sealed class TextReaderTests
{
    // A complete header: the lines of the commands start at line 5.
    private const string Header = "psdl-text 1\npage Slide 0 \"t\"\nsize 100 50\nbackground none\n";

    private const string SnapshotPath = "tests/PowerSharp.Graphics.Tests/Debug/Snapshots/TextWriterTests.EveryCommand_MatchesTheCommittedSnapshot.txt";

    // ------------------------------------------------------------------ round trips

    [TestMethod]
    public void Example_OfTheGrammarDocument_IsReadAndWrittenBackUnchanged()
    {
        string text = WithoutTagAndLink(ReadDocumentExample());

        DisplayList list = DisplayListTextReader.Read(text, new BoxResolver());

        Assert.AreEqual(text, DisplayListTextWriter.ToText(list));
        Assert.AreEqual(new PowerSharp.Primitives.Geometry.SizeF(960f, 540f), list.PageSize);
        Assert.AreEqual(PageKind.Slide, list.Info.Kind);
        Assert.AreEqual("Title slide", list.Info.Label);
        Assert.AreEqual("en-US", list.Info.Language);
        Assert.AreEqual("slide:256", list.Info.SourceElementRef);
    }

    [TestMethod]
    public void EveryCommand_CommittedText_IsReadAndWrittenBackUnchanged()
    {
        string text = ReadSnapshot();

        DisplayList list = DisplayListTextReader.Read(text, new BoxResolver());

        Assert.AreEqual(text, DisplayListTextWriter.ToText(list));
        Assert.AreEqual(PageKind.HandoutPage, list.Info.Kind);
        Assert.AreEqual(12, list.Info.Index);
    }

    [TestMethod]
    public void EveryCommand_ReadTwice_GivesTheSameTextAndTheSameList()
    {
        string text = ReadSnapshot();

        DisplayList first = DisplayListTextReader.Read(text, new BoxResolver());
        DisplayList second = DisplayListTextReader.Read(DisplayListTextWriter.ToText(first), new BoxResolver());

        Assert.AreEqual(DisplayListTextWriter.ToText(first), DisplayListTextWriter.ToText(second));
        Assert.AreEqual(first.Commands.Length, second.Commands.Length);
        Assert.AreEqual(first.Resources.PathCount, second.Resources.PathCount);
    }

    [TestMethod]
    public void EveryCommand_ReadUnderADifferentCulture_GivesTheSameText()
    {
        string text = ReadSnapshot();
        var odd = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        odd.NumberFormat.NumberDecimalSeparator = ",";
        odd.NumberFormat.NegativeSign = "\u2212";
        var cultures = new List<CultureInfo> { odd };
        foreach (string name in new[] { "de-DE", "ar-SA", "fa-IR", "tr-TR" })
        {
            try
            {
                cultures.Add(CultureInfo.GetCultureInfo(name));
            }
            catch (CultureNotFoundException)
            {
                // Globalization-invariant mode knows no other cultures; the odd clone above still runs.
            }
        }

        CultureInfo saved = CultureInfo.CurrentCulture;
        try
        {
            foreach (CultureInfo culture in cultures)
            {
                CultureInfo.CurrentCulture = culture;
                DisplayList list = DisplayListTextReader.Read(text, new BoxResolver());

                Assert.AreEqual(text, DisplayListTextWriter.ToText(list), culture.Name);
            }
        }
        finally
        {
            CultureInfo.CurrentCulture = saved;
        }
    }
    [TestMethod]
    public void FaceDefinition_IsResolvedByTheIdentityOfTheText()
    {
        FontFaceIdentity expected = new BoxGlyphFontFace("Second \"Face\"", 700, FontFaceStyle.Italic, 2).Identity;
        string digest = Convert.ToHexStringLower(expected.ContentHash);
        string text = Header + "face1 = Face \"Second \\\"Face\\\"\" index 2 style Italic hash sha256:" + digest + " weight 700\n";
        var resolver = new BoxResolver();

        _ = DisplayListTextReader.Read(text, resolver);

        Assert.HasCount(1, resolver.Requested);
        FontFaceIdentity requested = resolver.Requested[0];
        Assert.AreEqual("Second \"Face\"", requested.Family);
        Assert.AreEqual(700, requested.Weight);
        Assert.AreEqual(FontFaceStyle.Italic, requested.Style);
        Assert.AreEqual(FontFaceStretch.Normal, requested.Stretch);
        Assert.AreEqual(2, requested.FaceIndex);
        CollectionAssert.AreEqual(expected.ContentHash.ToArray(), requested.ContentHash.ToArray());
    }

    // ------------------------------------------------------------------ what the reader accepts besides the canonical text

    [TestMethod]
    public void Leniency_IndentationTabsCommentsBlankLinesAndCrLf_ReadLikeTheCanonicalText()
    {
        string canonical = Header.Replace("background none", "background rgba(1 0 0 1)", StringComparison.Ordinal)
            + "path1 = M 0 0 L 10 0 L 10 10 Z\npaint1 = Solid rgba(0 1 0 1)\nFillPath path1 paint1 NonZero\n";
        string lenient = "﻿psdl-text 1 // the version\r\n// a comment line\r\n\r\npage\tSlide  0\t\"t\"\r\n"
            + "  size 100\t50\r\nbackground #ff0000\r\n\t\tpath_a = M 0 0 L 1e1 0 L 10.00 010 Z // trailing\r\n"
            + "   paint_x = Solid #00FF00\r\n\r\nFillPath   path_a paint_x NonZero";

        DisplayList list = DisplayListTextReader.Read(lenient);

        Assert.AreEqual(canonical, DisplayListTextWriter.ToText(list));
    }

    [TestMethod]
    public void Leniency_ClausesInAnyOrder_AndDefaultsRestated_ReadLikeTheCanonicalText()
    {
        string canonical = Header
            + "path1 = M 0 0 L 10 0\n"
            + "stroke1 = width 2 cap Round join Bevel miterLimit 3 dash 4 2 dashOffset 1\n"
            + "paint1 = LinearGradient start (0 0) end (10 0) stop 0 rgba(1 0 0 1) stop 1 rgba(0 0 1 1) extend Reflect\n"
            + "StrokePath path1 stroke1 paint1\n";
        string lenient = Header
            + "path_1 = M 0 0 L 10 0\n"
            + "stroke_a = width 2 dashOffset 1 dash 4 2 join Bevel capsOnDashes true cap Round miterLimit 3\n"
            + "paint_1 = LinearGradient extend Reflect stop 1 rgba(0 0 1 1) end (10 0) space Srgb alpha Premultiplied start (0 0) stop 0 rgba(1 0 0 1)\n"
            + "StrokePath path_1 stroke_a paint_1\n";

        DisplayList list = DisplayListTextReader.Read(lenient);

        Assert.AreEqual(canonical, DisplayListTextWriter.ToText(list));
    }

    [TestMethod]
    public void Leniency_FillOverlay_AcceptsTheWrittenFormAndTheFormOfTheGrammar()
    {
        string written = Header
            + "paint1 = Solid rgba(1 0 0 1)\nPushLayer opacity 0.5 effect FillOverlay paint1 blend Multiply\nPopLayer\n";
        string grammar = Header
            + "paint1 = Solid rgba(1 0 0 1)\nPushLayer opacity 0.5 effect FillOverlay paint paint1 blend Multiply\nPopLayer\n";

        string first = DisplayListTextWriter.ToText(DisplayListTextReader.Read(written));
        string second = DisplayListTextWriter.ToText(DisplayListTextReader.Read(grammar));

        StringAssert.Contains(first, "PushLayer opacity 0.5 effect FillOverlay paint1 blend Multiply\n");
        Assert.AreEqual(first, second);
    }

    [TestMethod]
    public void Numbers_AreRoundedToAQuarterThousandthWithTiesToEven()
    {
        // 0.5/4096 is a tie between 0 and 1/4096 and goes to the even 0; 1.5/4096 is a tie between 1 and 2 and goes to 2.
        const string Text = "psdl-text 1\npage Slide 0 \"t\"\nsize 3e9 5E+1\nbackground rgba(0.0001220703125 0.0003662109375 0.1 1)\n";

        DisplayList list = DisplayListTextReader.Read(Text);

        Assert.AreEqual(3e9f, list.PageSize.Width);
        Assert.AreEqual(50f, list.PageSize.Height);
        Assert.IsNotNull(list.Background);
        Assert.AreEqual(0f, list.Background.Value.R);
        Assert.AreEqual(2f / 4096f, list.Background.Value.G);
        Assert.AreEqual(410f / 4096f, list.Background.Value.B);
    }

    [TestMethod]
    public void HexColors_AreBytesOver255RoundedLikeNumbers()
    {
        // 0x33 = 51 and 51/255 = 0.2, which is 819.2 steps of 1/4096; 0x66 = 102 and 0.4 is 1638.4 steps; 0x99 = 153 and 0.6 is 2457.6 steps; 0x80 = 128 and 128/255 is 2056.03 steps.
        const string Text = "psdl-text 1\npage Slide 0 \"t\"\nsize 10 10\nbackground #336699\n";
        const string WithAlpha = "psdl-text 1\npage Slide 0 \"t\"\nsize 10 10\nbackground #33669980\n";

        DisplayList list = DisplayListTextReader.Read(Text);
        DisplayList withAlpha = DisplayListTextReader.Read(WithAlpha);

        Assert.IsNotNull(list.Background);
        Assert.AreEqual(819f / 4096f, list.Background.Value.R);
        Assert.AreEqual(1638f / 4096f, list.Background.Value.G);
        Assert.AreEqual(2458f / 4096f, list.Background.Value.B);
        Assert.AreEqual(1f, list.Background.Value.A);
        Assert.IsNotNull(withAlpha.Background);
        Assert.AreEqual(2056f / 4096f, withAlpha.Background.Value.A);
    }

    [TestMethod]
    public void BlobNames_AreResolvedByTheLookupWithoutTheAt()
    {
        string digest = new('a', 64);
        BlobId blob = ParseBlob(digest);
        var asked = new List<string>();
        string text = Header + "img1 = Raster blob @pic_1 format Png size 2 2\nDrawImage img1 [1 0 0 1 0 0]\n";

        DisplayList list = DisplayListTextReader.Read(text, blobLookup: name =>
        {
            asked.Add(name);
            return name == "pic_1" ? blob : null;
        });

        Assert.HasCount(1, asked);
        Assert.AreEqual("pic_1", asked[0]);
        StringAssert.Contains(DisplayListTextWriter.ToText(list), "blob sha256:" + digest);
    }

    [TestMethod]
    public void BlobDigests_NeedNoLookup()
    {
        string digest = new('b', 64);
        string text = Header + "img1 = Raster blob sha256:" + digest + " format Png size 2 2\nDrawImage img1 [1 0 0 1 0 0]\n";

        string written = DisplayListTextWriter.ToText(DisplayListTextReader.Read(text));

        StringAssert.Contains(written, "blob sha256:" + digest);
    }

    [TestMethod]
    public void NestedSubListBlocks_ReadAndAreWrittenBack()
    {
        string text = Header
            + "sub1 = {\n"
            + "  sub2 = {\n"
            + "    path1 = M 0 0 L 1 1\n"
            + "    paint1 = Solid rgba(1 0 0 1)\n"
            + "    FillPath path1 paint1 NonZero\n"
            + "  }\n"
            + "  DrawList sub2 [1 0 0 1 3 4]\n"
            + "}\n"
            + "DrawList sub1 [1 0 0 1 0 0]\n";

        string written = DisplayListTextWriter.ToText(DisplayListTextReader.Read(text));

        Assert.AreEqual(text, written);
    }

    // ------------------------------------------------------------------ errors with their line and column

    [TestMethod]
    public void UnknownKeyword_IsReportedAtItsLineAndColumn()
    {
        DisplayListTextException error = Fails(Header + "  FillPth path1 paint1 NonZero\n", 5, 3);

        Assert.AreEqual("unknown keyword 'FillPth'", error.Detail);
        Assert.AreEqual("line 5, column 3: unknown keyword 'FillPth'", error.Message);
    }

    [TestMethod]
    public void NameThatIsNotDefined_IsReportedAtTheName()
    {
        string text = Header + "path1 = M 0 0 L 10 0 Z\nFillPath path1 paint9 NonZero\n";

        DisplayListTextException error = Fails(text, 6, 16);

        StringAssert.Contains(error.Detail, "'paint9' is not defined");
    }

    [TestMethod]
    public void NameOfTheWrongKind_IsReportedAtTheName()
    {
        string text = Header + "path1 = M 0 0 L 10 0 Z\nstroke1 = width 1\nFillPath path1 stroke1 NonZero\n";

        DisplayListTextException error = Fails(text, 7, 16);

        StringAssert.Contains(error.Detail, "expected a paint name");
    }

    [TestMethod]
    public void NameDefinedTwice_IsReportedAtTheSecondDefinition()
    {
        DisplayListTextException error = Fails(Header + "path1 = M 0 0 L 1 1\npath1 = M 0 0 L 2 2\n", 6, 1);

        StringAssert.Contains(error.Detail, "already defined");
    }

    [TestMethod]
    public void NameUsedBeforeItsDefinition_IsAnError()
    {
        DisplayListTextException error = Fails(Header + "FillPath path1 paint1 NonZero\npath1 = M 0 0 L 1 1\n", 5, 10);

        StringAssert.Contains(error.Detail, "not defined");
    }

    [TestMethod]
    public void ScopeThatIsNeverClosed_IsReportedAtItsOpener()
    {
        DisplayListTextException error = Fails(Header + "  PushTransform [1 0 0 1 5 5]\npath1 = M 0 0 L 1 1\n", 5, 3);

        StringAssert.Contains(error.Detail, "PushTransform");
    }

    [TestMethod]
    public void ScopeThatIsOpenAtTheEndOfASubListBlock_IsReportedAtItsOpener()
    {
        string text = Header + "sub1 = {\n  PushTransform [1 0 0 1 5 5]\n}\n";

        DisplayListTextException error = Fails(text, 6, 3);

        StringAssert.Contains(error.Detail, "PushTransform");
    }

    [TestMethod]
    public void PopWithoutAnOpener_IsReportedAtThePopAndKeepsTheBuilderException()
    {
        DisplayListTextException error = Fails(Header + "PopClip\n", 5, 1);

        Assert.IsInstanceOfType<InvalidOperationException>(error.InnerException);
    }

    [TestMethod]
    public void PopThatDoesNotMatchTheOpener_IsReportedAtThePop()
    {
        DisplayListTextException error = Fails(Header + "PushTransform [1 0 0 1 5 5]\n  PopClip\n", 6, 3);

        Assert.IsInstanceOfType<InvalidOperationException>(error.InnerException);
    }

    [TestMethod]
    public void SubListBlockThatIsNeverClosed_IsReportedAtItsName()
    {
        DisplayListTextException error = Fails(Header + "\n  sub1 = {\n    path1 = M 0 0 L 1 1\n", 6, 3);

        StringAssert.Contains(error.Detail, "sub1");
    }

    [TestMethod]
    public void ClosingBraceWithoutABlock_IsAnError()
    {
        Fails(Header + "}\n", 5, 1);
    }

    [TestMethod]
    public void GlyphRunBlockThatIsNeverClosed_IsReportedAtItsKeyword()
    {
        Fails(Header + "run1 = GlyphRun {\n  em 10\n", 5, 8);
    }

    [TestMethod]
    public void BuilderRejection_IsReportedAtTheCommandAndKeepsTheBuilderException()
    {
        DisplayListTextException error = Fails(Header + "  PushLayer opacity 2\n  PopLayer\n", 5, 3);

        Assert.IsInstanceOfType<ArgumentOutOfRangeException>(error.InnerException);
    }

    [TestMethod]
    public void BadEscape_IsReportedAtTheBackslash()
    {
        // BeginElement is 12 characters, a space, then the quote at column 14, a at 15 and the backslash at 16.
        DisplayListTextException error = Fails(Header + "BeginElement \"a\\qb\"\n", 5, 16);

        StringAssert.Contains(error.Detail, "escape");
    }

    [TestMethod]
    public void UnterminatedString_IsReportedAtItsQuote()
    {
        Fails(Header + "BeginElement \"abc\n", 5, 14);
    }

    [TestMethod]
    public void CharacterOfNoToken_IsReportedAtItsColumn()
    {
        DisplayListTextException error = Fails(Header + "FillPath $\n", 5, 10);

        StringAssert.Contains(error.Detail, "'$'");
    }

    [TestMethod]
    public void TabCountsAsOneColumn()
    {
        Fails(Header + "\t\tFillPth\n", 5, 3);
    }

    [TestMethod]
    public void ColumnCountsUtf16UnitsOfEarlierStrings()
    {
        // The string holds a character outside the BMP: two UTF-16 units. BeginElement is 12 characters, then a space, the quote at column 14, two units, the quote at 17, a space, and x at column 19.
        Fails(Header + "BeginElement \"\U0001F600\" x\n", 5, 19);
    }

    [TestMethod]
    public void NumberThatIsNotANumber_IsReportedAtTheToken()
    {
        Fails("psdl-text 1\npage Slide 0 \"t\"\nsize 100 abc\nbackground none\n", 3, 10);
    }

    [TestMethod]
    public void NumberThatIsTooLarge_IsReportedAtTheToken()
    {
        DisplayListTextException error = Fails("psdl-text 1\npage Slide 0 \"t\"\nsize 1e999 5\nbackground none\n", 3, 6);

        StringAssert.Contains(error.Detail, "too large");
    }

    [TestMethod]
    public void NotANumberAndInfinity_AreNotNumbers()
    {
        Fails("psdl-text 1\npage Slide 0 \"t\"\nsize NaN 5\nbackground none\n", 3, 6);
        Fails("psdl-text 1\npage Slide 0 \"t\"\nsize Infinity 5\nbackground none\n", 3, 6);
    }

    [TestMethod]
    public void WrongVersion_IsReportedAtTheVersionNumber()
    {
        Fails("psdl-text 2\npage Slide 0 \"t\"\nsize 1 1\nbackground none\n", 1, 11);
    }

    [TestMethod]
    public void EmptyText_IsAnError()
    {
        Fails(string.Empty, 1, 1);
        Fails("\n\n// only a comment\n", 4, 1);
    }

    [TestMethod]
    public void HeaderOutOfOrder_IsReportedAtTheLineThatIsOutOfPlace()
    {
        Fails("psdl-text 1\nsize 1 1\npage Slide 0 \"t\"\nbackground none\n", 2, 1);
        Fails("psdl-text 1\npage Slide 0 \"t\"\nbackground none\nsize 1 1\n", 3, 1);
    }

    [TestMethod]
    public void IncompleteHeader_IsAnError()
    {
        Fails("psdl-text 1\npage Slide 0 \"t\"\nsize 1 1\n", 4, 1);
    }

    [TestMethod]
    public void LanguageThatIsNotATag_IsReportedAtTheString()
    {
        // The page constructor rejects the tag; the error is at the language string.
        DisplayListTextException error = Fails("psdl-text 1\npage Slide 0 \"t\" lang \"not a tag\"\nsize 1 1\nbackground none\n", 2, 23);

        Assert.IsInstanceOfType<ArgumentException>(error.InnerException);
    }

    [TestMethod]
    public void ClauseGivenTwice_IsReportedAtTheSecondClause()
    {
        Fails(Header + "stroke1 = width 1 cap Round cap Flat\n", 5, 29);
    }

    [TestMethod]
    public void UnknownClause_IsReportedAtTheClause()
    {
        Fails(Header + "stroke1 = width 1 colour 3\n", 5, 19);
    }

    [TestMethod]
    public void UnknownEnumerationName_ListsTheNames()
    {
        DisplayListTextException error = Fails(Header + "path1 = M 0 0 L 1 1\nPushClip path1 Odd aliased\n", 6, 16);

        StringAssert.Contains(error.Detail, "NonZero, EvenOdd");
    }

    [TestMethod]
    public void PathThatStartsWithASegment_IsAnError()
    {
        Fails(Header + "path1 = L 1 1\n", 5, 9);
    }

    [TestMethod]
    public void SubpathWithoutASegment_IsReportedAtItsMoveTo()
    {
        Fails(Header + "path1 = M 0 0 L 1 1 M 5 5\n", 5, 21);
    }

    [TestMethod]
    public void TagsAndLinks_AreReportedAsNotSupportedYet()
    {
        DisplayListTextException tag = Fails(Header + "tag1 = Tag H1\n", 5, 8);
        StringAssert.Contains(tag.Detail, "StructureTag");
        DisplayListTextException begin = Fails(Header + "BeginTag tag1\n", 5, 1);
        StringAssert.Contains(begin.Detail, "StructureTag");
        DisplayListTextException link = Fails(Header + "link1 = Url \"x\"\n", 5, 9);
        StringAssert.Contains(link.Detail, "LinkTarget");
    }

    [TestMethod]
    public void FaceWithoutAResolver_OrOneThatDoesNotKnowTheFace_IsReportedAtTheDefinition()
    {
        string text = Header + "face1 = Face \"X\" hash sha256:" + new string('0', 64) + "\n";

        DisplayListTextException none = Fails(text, 5, 9);
        DisplayListTextException unknown = Fails(text, 5, 9, faces: new BoxResolver(known: false));

        StringAssert.Contains(none.Detail, "IFontFaceResolver");
        StringAssert.Contains(unknown.Detail, "does not know");
    }

    [TestMethod]
    public void FaceWithoutAHash_IsAnError()
    {
        Fails(Header + "face1 = Face \"X\" weight 400\n", 5, 9, faces: new BoxResolver());
    }

    [TestMethod]
    public void BlobNameWithoutALookup_OrOneThatDoesNotKnowIt_IsReportedAtTheName()
    {
        string text = Header + "img1 = Raster blob @pic format Png size 2 2\n";

        Fails(text, 5, 20);
        Fails(text, 5, 20, blobs: _ => null);
    }

    [TestMethod]
    public void BlobDigestThatIsNotSixtyFourHexDigits_IsAnError()
    {
        Fails(Header + "img1 = Raster blob sha256:abcd format Png size 2 2\n", 5, 20);
    }

    [TestMethod]
    public void TextLongerThanTheInputLimit_IsRefusedBeforeItIsRead()
    {
        ResourceLimits limits = ResourceLimits.Server with { MaxInputBytes = 20 };

        Fails(Header, 1, 1, limits: limits);
    }

    [TestMethod]
    public void SubListBlocksNestedDeeperThanTheLimit_AreAnErrorAtTheBrace()
    {
        ResourceLimits limits = ResourceLimits.Server with { MaxSubListDepth = 2 };
        string text = Header + "sub1 = {\n  sub2 = {\n    sub3 = {\n";

        Fails(text, 7, 12, limits: limits);
    }

    [TestMethod]
    public void NullText_Throws()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => DisplayListTextReader.Read(null!));
    }

    // ------------------------------------------------------------------ damaged text

    [TestMethod]
    public void EveryPrefixOfTheCommittedText_ReadsOrIsAnErrorWithAPosition()
    {
        string text = ReadSnapshot();
        var resolver = new BoxResolver();

        for (int length = 0; length < text.Length; length++)
        {
            AssertReadsOrFailsCleanly(text[..length], resolver);
        }
    }

    [TestMethod]
    public void EveryPrefixOfTheExample_ReadsOrIsAnErrorWithAPosition()
    {
        string text = WithoutTagAndLink(ReadDocumentExample());
        var resolver = new BoxResolver();

        for (int length = 0; length < text.Length; length++)
        {
            AssertReadsOrFailsCleanly(text[..length], resolver);
        }
    }

    [TestMethod]
    public void CommittedTextWithOneCharacterReplaced_ReadsOrIsAnErrorWithAPosition()
    {
        string text = ReadSnapshot();
        var resolver = new BoxResolver();
        char[] replacements = ['"', '(', ')', '{', '}', '-', '.', '9', '\n', '\\', '=', 'x'];

        for (int position = 0; position < text.Length; position += 5)
        {
            foreach (char replacement in replacements)
            {
                char[] damaged = text.ToCharArray();
                damaged[position] = replacement;
                AssertReadsOrFailsCleanly(new string(damaged), resolver);
            }
        }
    }

    [TestMethod]
    public void ManyOpenBlocksAndScopes_AreRefusedByTheLimitsAndNotByTheStack()
    {
        var blocks = new StringBuilder(Header);
        for (int i = 0; i < 5000; i++)
        {
            blocks.Append("sub").Append(i + 1).Append(" = {\n");
        }

        Fails(blocks.ToString(), 5 + ResourceLimits.Server.MaxSubListDepth, -1);

        var effects = new StringBuilder(Header);
        effects.Append("img1 = Raster blob sha256:").Append('c', 64).Append(" format Png size 1 1");
        for (int i = 0; i < 5000; i++)
        {
            effects.Append(" effect AlphaModulate (");
        }

        effects.Append('\n');
        Fails(effects.ToString(), 5, -1);
    }

    // ------------------------------------------------------------------ helpers

    // Reads the text that must fail; checks the position (a column of -1 is not checked) and returns the exception.
    private static DisplayListTextException Fails(
        string text,
        int line,
        int column,
        IFontFaceResolver? faces = null,
        Func<string, BlobId?>? blobs = null,
        ResourceLimits? limits = null)
    {
        DisplayListTextException error = Assert.ThrowsExactly<DisplayListTextException>(() => DisplayListTextReader.Read(text, faces, blobs, null, limits));
        Assert.AreEqual(line, error.Line, error.Message);
        if (column >= 0)
        {
            Assert.AreEqual(column, error.Column, error.Message);
        }

        StringAssert.StartsWith(error.Message, string.Create(CultureInfo.InvariantCulture, $"line {error.Line}, column {error.Column}: "));
        return error;
    }

    private static void AssertReadsOrFailsCleanly(string text, IFontFaceResolver resolver)
    {
        try
        {
            _ = DisplayListTextReader.Read(text, resolver);
        }
        catch (DisplayListTextException error)
        {
            Assert.IsGreaterThanOrEqualTo(1, error.Line);
            Assert.IsGreaterThanOrEqualTo(1, error.Column);
        }
    }

    private static BlobId ParseBlob(string digest)
    {
        Assert.IsTrue(BlobId.TryParse(digest, out BlobId id));
        return id;
    }

    private static string ReadSnapshot()
    {
        return File.ReadAllText(FindRepositoryFile(SnapshotPath), Encoding.UTF8).Replace("\r\n", "\n", StringComparison.Ordinal);
    }

    private static string ReadDocumentExample()
    {
        string document = File.ReadAllText(FindRepositoryFile("docs/formats/psdl-text.md"), Encoding.UTF8).Replace("\r\n", "\n", StringComparison.Ordinal);
        int heading = document.IndexOf("## 9. Example", StringComparison.Ordinal);
        Assert.IsGreaterThan(0, heading, "The document must have section 9.");
        int open = document.IndexOf("```\n", heading, StringComparison.Ordinal);
        int close = document.IndexOf("\n```", open + 4, StringComparison.Ordinal);
        Assert.IsTrue(open > 0 && close > open, "The example must be a fenced block.");
        return string.Concat(document.AsSpan(open + 4, close - (open + 4)), "\n");
    }

    // The example uses a structure tag and a link, whose types do not exist yet. Without them the same commands are written: the tag lines
    // and the link lines go, and what was inside the tag moves out one level.
    private static string WithoutTagAndLink(string example)
    {
        var text = new StringBuilder();
        bool inTag = false;
        foreach (string line in example.Split('\n'))
        {
            if (line.Length == 0)
            {
                continue;
            }

            if (line.StartsWith("tag1 = ", StringComparison.Ordinal) || line.StartsWith("link1 = ", StringComparison.Ordinal) || line.StartsWith("Link ", StringComparison.Ordinal))
            {
                continue;
            }

            if (line == "BeginTag tag1")
            {
                inTag = true;
                continue;
            }

            if (line == "EndTag")
            {
                inTag = false;
                continue;
            }

            text.Append(inTag ? line[2..] : line).Append('\n');
        }

        // path6 is only used by the link.
        return text.ToString().Replace("path6 = M 60 60 L 120 60 L 120 100 L 60 100 Z\n", string.Empty, StringComparison.Ordinal);
    }

    private static string FindRepositoryFile(string relativePath)
    {
        string? directory = AppContext.BaseDirectory;
        while (directory is not null)
        {
            if (File.Exists(System.IO.Path.Combine(directory, "PowerSharp.slnx")))
            {
                return System.IO.Path.Combine(directory, relativePath);
            }

            directory = System.IO.Path.GetDirectoryName(directory);
        }

        throw new FileNotFoundException("PowerSharp.slnx was not found above the test assembly.");
    }

    // Supplies the box-glyph face under the identity that the text names. A resolver with known = false knows no face.
    private sealed class BoxResolver : IFontFaceResolver
    {
        private readonly bool _known;

        internal BoxResolver(bool known = true)
        {
            _known = known;
        }

        internal List<FontFaceIdentity> Requested { get; } = [];

        public IFontFaceRef? Resolve(FontFaceIdentity identity)
        {
            Requested.Add(identity);
            return _known ? new BoxGlyphFontFace(identity.Family, identity.Weight, identity.Style, identity.FaceIndex) : null;
        }
    }
}

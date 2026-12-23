// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Formats.Ppt;
using PowerSharp.Formats.Ppt.Document;
using PowerSharp.Formats.Ppt.Text;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.RichText;
using PowerSharp.Tests.Formats.Ppt.Document;

namespace PowerSharp.Tests.Formats.Ppt.Text;

/// <summary>The sources and characters of text (T22.06.01, FR-PPT-090 to FR-PPT-093, FR-PPT-111, FR-PPT-400).</summary>
[TestClass]
public sealed class TextSourceResolverTests
{
    private const ushort OutlineRefType = 0x0F9E;

    [TestMethod]
    public void Fill_BytesAtom_IsOneCharacterPerByte()
    {
        // 0x80 to 0x9F are the characters U+0080 to U+009F, not those of a Windows code page.
        TextBody body = new PptText(PptText.Header(4), PptText.Bytes("Caf\u00E9 \u0085\ta")).Fill();

        Assert.AreEqual("Caf\u00E9 \u0085\ta", body.Paragraphs.Single().Runs.Single().Text);
    }

    [TestMethod]
    public void Fill_CharsAtom_SplitsParagraphsAndLines()
    {
        TextBody body = new PptText(PptText.Header(4), PptText.Chars("\u4E2D\vx\r\rlast")).Fill();

        Assert.HasCount(3, body.Paragraphs);
        Assert.IsInstanceOfType<Run>(body.Paragraphs[0].Items[0]);
        Assert.IsInstanceOfType<LineBreak>(body.Paragraphs[0].Items[1]);
        Assert.AreEqual("\u4E2D", ((Run)body.Paragraphs[0].Items[0]).Text);
        Assert.IsEmpty(body.Paragraphs[1].Items);
        Assert.AreEqual("last", body.Paragraphs[2].Runs.Single().Text);
    }

    [TestMethod]
    public void Fill_UnpairedSurrogateAndControl_AreReplacedAndReported()
    {
        var text = new PptText(PptText.Header(4), PptText.Chars("a\uD83Db\uD83D\uDE00c\u0001"));

        TextBody body = text.Fill();

        Assert.AreEqual("a\uFFFDb\uD83D\uDE00c\uFFFD", body.Paragraphs.Single().Runs.Single().Text);
        PptText.AssertSequence(text.Codes, "PS2226");
    }

    [TestMethod]
    public void Fill_RunBoundaryInsideASurrogatePair_KeepsThePair()
    {
        byte[] style = new ByteWriter().U32(4).U16(0).U32(0).U32(2).U32(1).U16(1).U32(2).U32(0).ToArray();
        TextBody body = new PptText(PptText.Header(4), PptText.Chars("a\uD83D\uDE00"), PptRecords.Atom(PptText.StyleType, style)).Fill();

        Assert.AreEqual("a\uD83D\uDE00", string.Concat(body.Paragraphs.Single().Runs.Select(static r => r.Text)));
    }

    [TestMethod]
    public void Fill_EmptyText_KeepsTheTerminatingRun()
    {
        byte[] style = new ByteWriter().U32(1).U16(0).U32(0x800).U16(1).U32(1).U32(0x20000).U16(12).ToArray();
        TextBody body = new PptText(PptText.Header(4), PptRecords.Atom(PptText.StyleType, style)).Fill();

        Paragraph paragraph = body.Paragraphs.Single();
        Assert.IsEmpty(paragraph.Items);
        Assert.AreEqual(TextAlignment.Center, paragraph.Properties.Alignment);
        Assert.AreEqual(Length.FromPoints(12), paragraph.EndProperties.Size);
    }

    [TestMethod]
    public void Fill_ParagraphThatEndsWithText_DeclaresNoEndProperties()
    {
        byte[] style = new ByteWriter().U32(3).U16(0).U32(0).U32(3).U32(0x20000).U16(12).ToArray();
        TextBody body = new PptText(PptText.Header(4), PptText.Bytes("ab"), PptRecords.Atom(PptText.StyleType, style)).Fill();

        Assert.AreEqual(Length.FromPoints(12), body.Paragraphs.Single().Runs.Single().Properties.Size);
        Assert.IsNull(body.Paragraphs.Single().EndProperties.Size);
    }

    [TestMethod]
    public void Resolve_OutlineReference_TakesTheBlock()
    {
        (byte[] stream, OutlineTextBlock[] blocks) = Outline("first", "second");
        var text = new PptText(Reference(1), blocks, stream);

        Assert.AreEqual(1, text.Source!.OutlineIndex);
        Assert.AreEqual(1u, text.Source.TextType);
        Assert.AreEqual("second", text.Fill().Paragraphs.Single().Runs.Single().Text);
        Assert.IsEmpty(text.Codes);
    }

    [TestMethod]
    [DataRow(2u)]
    [DataRow(uint.MaxValue)]
    public void Resolve_IndexOutOfRange_HasNoTextAndReportsPS2223(uint index)
    {
        (byte[] stream, OutlineTextBlock[] blocks) = Outline("first", "second");
        var text = new PptText(Reference(index), blocks, stream);

        Assert.IsNull(text.Source);
        PptText.AssertSequence(text.Codes, "PS2223");
    }

    [TestMethod]
    public void Resolve_TextAndReference_TakesTheTextAndReportsPS2223()
    {
        (byte[] stream, OutlineTextBlock[] blocks) = Outline("first");
        byte[] box = PptRecords.Container(
            PptText.TextboxType, 0, PptRecords.Atom(OutlineRefType, PptRecords.U32(0)), PptText.Header(4), PptText.Bytes("own"));
        var text = new PptText(box, blocks, stream);

        Assert.AreEqual("own", text.Fill().Paragraphs.Single().Runs.Single().Text);
        PptText.AssertSequence(text.Codes, "PS2223");
    }

    [TestMethod]
    public void Decode_MoreCharactersThanTheLimit_Throws()
    {
        var text = new PptText(PptText.Header(4), PptText.Bytes("abcd"));
        PptLimits limits = PptLimits.Default with { MaxTextAtomCharacters = 3 };

        Assert.ThrowsExactly<ResourceLimitExceededException>(
            () => TextDecoder.Decode(text.Reader, text.Source!.Characters!.Value, limits, text.Reporter));
    }

    private static byte[] Reference(uint index)
    {
        return PptRecords.Container(PptText.TextboxType, 0, PptRecords.Atom(OutlineRefType, PptRecords.U32(index)));
    }

    private static (byte[] Stream, OutlineTextBlock[] Blocks) Outline(params string[] texts)
    {
        var stream = new System.Collections.Generic.List<byte>();
        var blocks = new OutlineTextBlock[texts.Length];
        for (int i = 0; i < texts.Length; i++)
        {
            int start = stream.Count;
            stream.AddRange(PptText.Header((uint)i));
            stream.AddRange(PptRecords.Atom(PptText.BytesType, Encoding.Latin1.GetBytes(texts[i])));
            blocks[i] = new OutlineTextBlock(i, (uint)i, start, stream.Count);
        }

        return ([.. stream], blocks);
    }
}

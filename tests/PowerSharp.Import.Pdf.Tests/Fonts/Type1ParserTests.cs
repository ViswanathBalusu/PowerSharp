// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Import.Pdf.Fonts;
using PowerSharp.Import.Pdf.Fonts.Type1;
using PowerSharp.Import.Pdf.Tests.Fixtures;
using PowerSharp.Testing;

namespace PowerSharp.Import.Pdf.Tests.Fonts;

/// <summary>The files and the encryption of Type 1 fonts (T31.11.05).</summary>
[TestClass]
[Requirement("FR-IMP-187")]
public sealed class Type1ParserTests
{
    // Adobe Type 1 Font Format, sections 6.6 and 7.3: the character C before and after encryption.
    private const string PlainC = "BDF9B40D8BEF038BEF01F8ECEF018B16F95006EF07FCEC06F88807F8EC06EF07FD5006090E";
    private const string EncryptedC = "10BF31704FAB5B1F03F9B68B1F39A66521B1841F1481697F8E12B7F7DDD6E3D7248D965B1CD45E2114";

    private static readonly Dictionary<string, string> s_glyphs = new()
    {
        [".notdef"] = "0 250 hsbw endchar",
        ["A"] = "50 600 hsbw 100 hlineto 100 vlineto closepath endchar",
        ["space"] = "0 300 hsbw endchar",
    };

    [TestMethod]
    public void Decrypt_ReadsTheExampleOfTheSpecification()
    {
        byte[] plain = Eexec.Decrypt(Convert.FromHexString(EncryptedC), Eexec.CharstringKey, 4);

        Assert.AreEqual(PlainC, Convert.ToHexString(plain));
        Assert.AreEqual(PlainC, Convert.ToHexString(Type1FontWriter.Assemble("50 800 hsbw 0 100 vstem 0 100 hstem 600 100 hstem 0 hmoveto 700 hlineto 100 vlineto -600 hlineto 500 vlineto 600 hlineto 100 vlineto -700 hlineto closepath endchar")));
        Assert.AreEqual("0102", Convert.ToHexString(Eexec.Decrypt([1, 2], Eexec.CharstringKey, -1)));
        Assert.IsEmpty(Eexec.Decrypt([1, 2, 3, 4], Eexec.CharstringKey, 4));
    }

    [TestMethod]
    [DataRow(0, 4, "RD")]
    [DataRow(1, 4, "RD")]
    [DataRow(2, 4, "RD")]
    [DataRow(0, 0, "-|")]
    [DataRow(1, 7, "-|")]
    [DataRow(2, -1, "RD")]
    public void Parse_ReadsEveryForm(int form, int randomBytes, string readOperator)
    {
        byte[] file = new Type1FontWriter { Glyphs = s_glyphs, RandomBytes = randomBytes, ReadOperator = readOperator }.Write((Type1Form)form);
        var context = new PdfOpenContext();

        Type1Program program = Type1Parser.Parse(file, context.Guard)!;

        Assert.AreEqual("TestFont", program.FontName);
        Assert.AreEqual(randomBytes, program.RandomBytes);
        CollectionAssert.AreEqual(s_glyphs.Keys.ToArray(), program.GlyphNames.ToArray());
        Assert.HasCount(4, program.Subroutines);
        Assert.AreSame(Encodings.Standard, program.Encoding);
        Assert.IsFalse(program.IsDamaged);
        Assert.AreEqual(0, context.Count("PS3104"));
        foreach ((string name, string charstring) in s_glyphs)
        {
            CollectionAssert.AreEqual(Type1FontWriter.Assemble(charstring), Eexec.Decrypt(program.Charstrings[name].Span, Eexec.CharstringKey, randomBytes));
        }
    }

    [TestMethod]
    [DataRow("/Encoding 256 array 0 1 255 {1 index exch /.notdef put} for\ndup 65 /B put\ndup 8#102 /C put\ndup 16#ff /D put\nreadonly def", 65, "B")]
    [DataRow("/Encoding 256 array 0 1 255 {1 index exch /.notdef put} for\ndup 65 /B put\ndup 8#102 /C put\ndup 16#ff /D put\nreadonly def", 66, "C")]
    [DataRow("/Encoding 256 array 0 1 255 {1 index exch /.notdef put} for\ndup 65 /B put\ndup 8#102 /C put\ndup 16#ff /D put\nreadonly def", 255, "D")]
    [DataRow("/Encoding [ /.notdef /X /Y ] def", 2, "Y")]
    [DataRow("/Encoding [ /.notdef /X /Y ] def", 0, null)]
    [DataRow("% no encoding", 65, "A")]
    public void Parse_ReadsTheEncoding(string encoding, int code, string? name)
    {
        byte[] file = new Type1FontWriter { Glyphs = s_glyphs, Encoding = encoding }.Write();

        Type1Program program = Type1Parser.Parse(file, new PdfOpenContext().Guard)!;

        Assert.AreEqual(name, program.Encoding[code]);
        Assert.HasCount(3, program.GlyphNames);
    }

    [TestMethod]
    [DataRow("[0.0005 0 0.0001 0.0005 0 0]", 0.0005, 0.0001)]
    [DataRow("{0.002 0 0 0.002 0 0}", 0.002, 0)]
    [DataRow("[0 0 0 0 0 0]", 0.001, 0)]
    [DataRow("[1 0]", 0.001, 0)]
    public void Parse_ReadsTheMatrix(string matrix, double a, double c)
    {
        Type1Program program = Type1Parser.Parse(new Type1FontWriter { Glyphs = s_glyphs, Matrix = matrix }.Write(), new PdfOpenContext().Guard)!;

        Assert.AreEqual(a, program.FontMatrix[0]);
        Assert.AreEqual(c, program.FontMatrix[2]);
    }

    [TestMethod]
    public void Parse_KeepsTheGlyphsBeforeTheEnd_OfATruncatedFile()
    {
        byte[] file = new Type1FontWriter { Glyphs = s_glyphs }.Write();
        int trailer = 8 * 65 + 12;
        var context = new PdfOpenContext();

        // The last glyph, "space", is cut in the middle: its entry is followed by 100 bytes or so of PostScript.
        Type1Program program = Type1Parser.Parse(file.AsMemory(0, file.Length - trailer - 112), context.Guard)!;

        Assert.AreEqual(".notdef A", string.Join(' ', program.GlyphNames));
        Assert.IsTrue(program.IsDamaged);
        Assert.AreEqual(1, context.Count("PS3104"));
    }

    [TestMethod]
    public void Parse_NeverFails_WhereverTheFileEnds()
    {
        foreach (Type1Form form in Enum.GetValues<Type1Form>())
        {
            byte[] file = new Type1FontWriter { Glyphs = s_glyphs }.Write(form);
            for (int length = 0; length < file.Length; length += 3)
            {
                Type1Program? program = Type1Parser.Parse(file.AsMemory(0, length), new PdfOpenContext().Guard);
                Assert.IsTrue(program is null || program.GlyphNames.Count is > 0 and <= 3);
            }
        }
    }

    [TestMethod]
    public void Parse_ReturnsNull_WithoutCharstrings()
    {
        var context = new PdfOpenContext();

        Assert.IsNull(Type1Parser.Parse("%!PS-AdobeFont-1.0\ncurrentfile eexec\n"u8.ToArray(), context.Guard));
        Assert.AreEqual(1, context.Count("PS3104"));
    }
}

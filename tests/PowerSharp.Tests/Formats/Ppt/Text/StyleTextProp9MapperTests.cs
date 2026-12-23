// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Formats.Ppt.Tables;
using PowerSharp.Formats.Ppt.Text;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Blobs;
using PowerSharp.RichText;

namespace PowerSharp.Tests.Formats.Ppt.Text;

/// <summary>Picture bullets and automatic numbers (T22.07.02, FR-PPT-098).</summary>
[TestClass]
public sealed class StyleTextProp9MapperTests
{
    // TextAutoNumberSchemeEnum of [MS-PPT] in the order of the values from 0x0000, without the prefix ANM_.
    private static readonly string[] s_schemes =
    [
        "AlphaLcPeriod", "AlphaUcPeriod", "ArabicParenRight", "ArabicPeriod", "RomanLcParenBoth", "RomanLcParenRight", "RomanLcPeriod",
        "RomanUcPeriod", "AlphaLcParenBoth", "AlphaLcParenRight", "AlphaUcParenBoth", "AlphaUcParenRight", "ArabicParenBoth", "ArabicPlain",
        "RomanUcParenBoth", "RomanUcParenRight", "ChsPlain", "ChsPeriod", "CircleNumDBPlain", "CircleNumWDBWhitePlain", "CircleNumWDBBlackPlain",
        "ChtPlain", "ChtPeriod", "Arabic1Minus", "Arabic2Minus", "Hebrew2Minus", "JpnKorPlain", "JpnKorPeriod", "ArabicDbPlain", "ArabicDbPeriod",
        "ThaiAlphaPeriod", "ThaiAlphaParenRight", "ThaiAlphaParenBoth", "ThaiNumPeriod", "ThaiNumParenRight", "ThaiNumParenBoth", "HindiAlphaPeriod",
        "HindiNumPeriod", "JpnChsDBPeriod", "HindiNumParenRight", "HindiAlpha1Period",
    ];

    [TestMethod]
    public void TryGet_EveryValue_HasTheSchemeOfItsName()
    {
        Assert.HasCount(41, s_schemes);
        for (int i = 0; i < s_schemes.Length; i++)
        {
            // The names of the two standards differ in the ending, in the prefix of the East Asian schemes and in the letters "WDB".
            string name = s_schemes[i];
            string expected = name is ['C', 'h', 's' or 't', ..] or ['J', 'p', 'n', ..] ? "Ea1" + name : name;
            expected = expected.Replace("ParenRight", "ParenR", System.StringComparison.Ordinal).Replace("NumWDB", "NumWd", System.StringComparison.Ordinal);

            Assert.IsTrue(AutoNumberSchemeMap.TryGet((ushort)i, out AutoNumberScheme scheme));
            Assert.AreEqual(expected, scheme.ToString(), ignoreCase: true);
        }
    }

    [TestMethod]
    public void TryGet_All41Values_AreDistinctAndReverse()
    {
        var seen = Enumerable.Range(0, 41).Select(static i =>
        {
            Assert.IsTrue(AutoNumberSchemeMap.TryGet((ushort)i, out AutoNumberScheme scheme));
            Assert.IsTrue(AutoNumberSchemeMap.TryGetValue(scheme, out ushort value));
            Assert.AreEqual(i, value);
            return scheme;
        }).ToHashSet();

        Assert.HasCount(41, seen);
        Assert.IsFalse(AutoNumberSchemeMap.TryGet(41, out _));
    }

    [TestMethod]
    public void Apply_PictureBullet_WinsOverNumbers()
    {
        var image = new ImageReference(BlobId.Compute([1, 2, 3]));
        var target = new ParagraphProperties();

        StyleTextProp9Mapper.Apply(new TextPFException9(4, true, 3, 1), target, true, index => index == 4 ? image : null);

        Assert.AreEqual(image, ((Bullet.Picture)target.Bullet!).Image);
    }

    [TestMethod]
    public void Apply_MissingPicture_FallsBack()
    {
        var target = new ParagraphProperties();
        StyleTextProp9Mapper.Apply(new TextPFException9(4, null, null, 1), target, true, static _ => null);
        Assert.IsNull(target.Bullet);
        StyleTextProp9Mapper.Apply(new TextPFException9(null, true, null, -3), target, false, null);
        Assert.IsNull(target.Bullet);
        StyleTextProp9Mapper.Apply(new TextPFException9(null, true, null, -3), target, true, null);
        Assert.AreEqual(new Bullet.AutoNumber(AutoNumberScheme.ArabicPeriod, 1), target.Bullet);
    }

    [TestMethod]
    public void Assign_FollowsTheGroupsOfTheRuns()
    {
        // Runs of groups 0 0 1 3 0: items 0, 0, 1, 3 (2 is passed over) and 16 (4 to 15 are).
        int[] groups = [0, 0, 1, 3, 0];

        PptText.AssertSequence(StyleTextProp9Mapper.Assign(5, i => groups[i], 17), 0, 0, 1, 3, 16);
        PptText.AssertSequence(StyleTextProp9Mapper.Assign(5, i => groups[i], 2), 0, 0, 1, -1, -1);
    }

    [TestMethod]
    public void Fill_NumberedParagraphs()
    {
        // Two paragraphs with bullets; their characters are in the groups 0 and 1.
        byte[] style = new ByteWriter().U32(5).U16(0).U32(1).U16(1).U32(2).U32(0x400).U16(0).U32(3).U32(0x400).U16(0x400).ToArray();
        byte[] style9 = new ByteWriter().U32(0x3000000).U16(1, 3, 1).U32(0).U32(0).U32(0x3000000).U16(1, 7, 4).U32(0).U32(0).ToArray();
        var text = new PptText(PptText.Header(4), PptText.Bytes("a\rbc"), Document.PptRecords.Atom(PptText.StyleType, style));

        TextBody body = text.Fill(new TextExtensions { Style9 = StyleTextProp9Mapper.Read(style9) });

        PptText.AssertSequence(
            [.. body.Paragraphs.Select(static p => p.Properties.Bullet)],
            new Bullet.AutoNumber(AutoNumberScheme.ArabicPeriod, 1),
            new Bullet.AutoNumber(AutoNumberScheme.RomanUcPeriod, 4));
    }

    [TestMethod]
    public void Read_CutData_GivesCompleteItems()
    {
        byte[] data = new ByteWriter().U32(0x3000000).U16(1, 3, 1).U32(0).U32(0).ToArray();
        for (int length = 0; length < data.Length; length++)
        {
            Assert.IsEmpty(StyleTextProp9Mapper.Read(data.AsSpan(0, length)));
        }

        Assert.HasCount(1, StyleTextProp9Mapper.Read(data));
    }
}

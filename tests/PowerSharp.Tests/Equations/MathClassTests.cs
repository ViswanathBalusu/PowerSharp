// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Security.Cryptography;
using PowerSharp.Equations;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Equations;

/// <summary>Tests of the generated math class table (T19.08.02, FR-MTH-183, chapter 19 section 6.6.2).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-MTH-183")]
public sealed class MathClassTests
{
    // ---- The table agrees with MathClass.txt ----

    [TestMethod]
    public void InputFile_IsThePinnedMathClassTxtOfUnicode17()
    {
        byte[] bytes = File.ReadAllBytes(EquationTestData.UcdFile("MathClass.txt"));
        Assert.AreEqual(EquationTestData.MathClassSha256, Convert.ToHexStringLower(SHA256.HashData(bytes)));
    }

    [TestMethod]
    public void EveryListedCodePoint_HasTheClassOfTheFile()
    {
        Dictionary<int, UnicodeMathClass> file = EquationTestData.ReadMathClassFile();

        Assert.HasCount(MathClass.ListedCount, file);
        foreach ((int codePoint, UnicodeMathClass expected) in file)
        {
            Assert.IsTrue(MathClass.TryGet(codePoint, out UnicodeMathClass actual), $"U+{codePoint:X4}");
            Assert.AreEqual(expected, actual, $"U+{codePoint:X4}");
            Assert.AreEqual(expected, MathClass.Get(codePoint), $"U+{codePoint:X4}");
        }
    }

    [TestMethod]
    public void EveryUnlistedCodePoint_IsNormalAndNotFound()
    {
        Dictionary<int, UnicodeMathClass> file = EquationTestData.ReadMathClassFile();
        int unlisted = 0;
        for (int codePoint = 0; codePoint <= 0x2FFF; codePoint++)
        {
            if (file.ContainsKey(codePoint))
            {
                continue;
            }

            Assert.IsFalse(MathClass.TryGet(codePoint, out UnicodeMathClass mathClass), $"U+{codePoint:X4}");
            Assert.AreEqual(UnicodeMathClass.Normal, mathClass, $"U+{codePoint:X4}");
            Assert.AreEqual(UnicodeMathClass.Normal, MathClass.Get(codePoint), $"U+{codePoint:X4}");
            unlisted++;
        }

        Assert.IsGreaterThan(8000, unlisted);
    }

    [TestMethod]
    [DataRow(0x4E00)]
    [DataRow(0x1F600)]
    [DataRow(0x10FFFF)]
    [DataRow(0x110000)]
    [DataRow(-1)]
    public void CodePointsOutsideTheFile_AreNotFound(int codePoint)
    {
        Assert.IsFalse(MathClass.TryGet(codePoint, out UnicodeMathClass mathClass));
        Assert.AreEqual(UnicodeMathClass.Normal, mathClass);
    }

    [TestMethod]
    public void Table_IsStoredAsFewerRunsThanCodePoints()
    {
        Assert.IsGreaterThan(300, MathClass.RunCount);
        Assert.IsLessThan(MathClass.ListedCount, MathClass.RunCount);
        Assert.IsGreaterThan(2500, MathClass.ListedCount);
    }

    // ---- Sample classes ----

    [TestMethod]
    [DataRow(0x0041, "Alphabetic")]
    [DataRow(0x007A, "Alphabetic")]
    [DataRow(0x03B1, "Alphabetic")]
    [DataRow(0x1D400, "Alphabetic")]
    [DataRow(0x0030, "Normal")]
    [DataRow(0x0020, "Space")]
    [DataRow(0x002B, "Vary")]
    [DataRow(0x00B1, "Vary")]
    [DataRow(0x2212, "Vary")]
    [DataRow(0x00D7, "Binary")]
    [DataRow(0x2228, "Binary")]
    [DataRow(0x003D, "Relation")]
    [DataRow(0x003C, "Relation")]
    [DataRow(0x2264, "Relation")]
    [DataRow(0x2192, "Relation")]
    [DataRow(0x0028, "Opening")]
    [DataRow(0x0029, "Closing")]
    [DataRow(0x27E8, "Opening")]
    [DataRow(0x002C, "Punctuation")]
    [DataRow(0x007C, "Fence")]
    [DataRow(0x2016, "Fence")]
    [DataRow(0x2211, "Large")]
    [DataRow(0x222B, "Large")]
    [DataRow(0x0302, "Diacritic")]
    public void Get_ReturnsTheClassOfTheCharacter(int codePoint, string expected)
    {
        Assert.AreEqual(Enum.Parse<UnicodeMathClass>(expected), MathClass.Get(codePoint));
    }

    [TestMethod]
    public void MathAlphanumericBlock_IsAlphabeticWhereTheFileListsIt()
    {
        // Bold capital A to bold small z are all alphabetic; the reserved holes of the block are not listed.
        for (int codePoint = 0x1D400; codePoint <= 0x1D433; codePoint++)
        {
            Assert.AreEqual(UnicodeMathClass.Alphabetic, MathClass.Get(codePoint), $"U+{codePoint:X4}");
        }
    }

    // ---- Chapter 19 section 6.6.2: classes to atom classes ----

    [TestMethod]
    [DataRow("Normal", "Ord")]
    [DataRow("Alphabetic", "Ord")]
    [DataRow("Binary", "Bin")]
    [DataRow("Relation", "Rel")]
    [DataRow("Opening", "Open")]
    [DataRow("Closing", "Close")]
    [DataRow("Punctuation", "Punct")]
    [DataRow("Large", "Op")]
    [DataRow("Vary", "Bin")]
    [DataRow("Unary", "Ord")]
    [DataRow("Diacritic", "Ord")]
    [DataRow("Space", "Ord")]
    [DataRow("GlyphPart", "Ord")]
    [DataRow("Special", "Ord")]
    public void ToAtomClass_FollowsTheRuleOfSection6_6_2(string mathClassName, string expectedName)
    {
        UnicodeMathClass mathClass = Enum.Parse<UnicodeMathClass>(mathClassName);
        MathAtomClass expected = Enum.Parse<MathAtomClass>(expectedName);
        Assert.AreEqual(expected, MathClass.ToAtomClass(mathClass));
        Assert.AreEqual(expected, MathClass.ToAtomClass(mathClass, fenceOpens: false));
    }

    [TestMethod]
    public void ToAtomClass_FenceIsOpenOrCloseByPosition()
    {
        Assert.AreEqual(MathAtomClass.Open, MathClass.ToAtomClass(UnicodeMathClass.Fence, fenceOpens: true));
        Assert.AreEqual(MathAtomClass.Close, MathClass.ToAtomClass(UnicodeMathClass.Fence, fenceOpens: false));
        Assert.AreEqual(MathAtomClass.Open, MathClass.ToAtomClass(UnicodeMathClass.Fence));
    }

    [TestMethod]
    public void ToAtomClass_CoversEveryClassAndNeverReturnsInner()
    {
        foreach (UnicodeMathClass mathClass in Enum.GetValues<UnicodeMathClass>())
        {
            Assert.AreNotEqual(MathAtomClass.Inner, MathClass.ToAtomClass(mathClass), mathClass.ToString());
            Assert.AreNotEqual(MathAtomClass.Inner, MathClass.ToAtomClass(mathClass, fenceOpens: false), mathClass.ToString());
        }

        Assert.HasCount(15, Enum.GetValues<UnicodeMathClass>());
        Assert.Throws<ArgumentOutOfRangeException>(() => MathClass.ToAtomClass((UnicodeMathClass)99));
    }

    [TestMethod]
    [DataRow('x', "Ord")]
    [DataRow('7', "Ord")]
    [DataRow('+', "Bin")]
    [DataRow('=', "Rel")]
    [DataRow('(', "Open")]
    [DataRow(')', "Close")]
    [DataRow(',', "Punct")]
    [DataRow('∑', "Op")]
    [DataRow('→', "Rel")]
    [DataRow('一', "Ord")]
    public void GetAtomClass_MapsTheClassOfTheCharacter(char character, string expected)
    {
        Assert.AreEqual(Enum.Parse<MathAtomClass>(expected), MathClass.GetAtomClass(character));
    }

    [TestMethod]
    public void GetAtomClass_FenceBar_FollowsPosition()
    {
        Assert.AreEqual(MathAtomClass.Open, MathClass.GetAtomClass('|', fenceOpens: true));
        Assert.AreEqual(MathAtomClass.Close, MathClass.GetAtomClass('|', fenceOpens: false));
    }
}

// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Primitives.Colors;
using PowerSharp.Testing;

namespace PowerSharp.Primitives.Tests;

[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class ColorTokenTests
{
    // The tokens of ST_SchemeColorVal and ST_SystemColorVal as spec 04 section 3.4 and 6.11 list them, written out
    // here independently of the tables under test.
    private static readonly (SchemeColor Color, string Token)[] s_schemeColors =
    [
        (SchemeColor.Background1, "bg1"),
        (SchemeColor.Text1, "tx1"),
        (SchemeColor.Background2, "bg2"),
        (SchemeColor.Text2, "tx2"),
        (SchemeColor.Accent1, "accent1"),
        (SchemeColor.Accent2, "accent2"),
        (SchemeColor.Accent3, "accent3"),
        (SchemeColor.Accent4, "accent4"),
        (SchemeColor.Accent5, "accent5"),
        (SchemeColor.Accent6, "accent6"),
        (SchemeColor.Hyperlink, "hlink"),
        (SchemeColor.FollowedHyperlink, "folHlink"),
        (SchemeColor.PlaceholderColor, "phClr"),
        (SchemeColor.Dark1, "dk1"),
        (SchemeColor.Light1, "lt1"),
        (SchemeColor.Dark2, "dk2"),
        (SchemeColor.Light2, "lt2"),
    ];

    private static readonly (SystemColor Color, string Token)[] s_systemColors =
    [
        (SystemColor.ScrollBar, "scrollBar"),
        (SystemColor.Background, "background"),
        (SystemColor.ActiveCaption, "activeCaption"),
        (SystemColor.InactiveCaption, "inactiveCaption"),
        (SystemColor.Menu, "menu"),
        (SystemColor.Window, "window"),
        (SystemColor.WindowFrame, "windowFrame"),
        (SystemColor.MenuText, "menuText"),
        (SystemColor.WindowText, "windowText"),
        (SystemColor.CaptionText, "captionText"),
        (SystemColor.ActiveBorder, "activeBorder"),
        (SystemColor.InactiveBorder, "inactiveBorder"),
        (SystemColor.AppWorkspace, "appWorkspace"),
        (SystemColor.Highlight, "highlight"),
        (SystemColor.HighlightText, "highlightText"),
        (SystemColor.ButtonFace, "btnFace"),
        (SystemColor.ButtonShadow, "btnShadow"),
        (SystemColor.GrayText, "grayText"),
        (SystemColor.ButtonText, "btnText"),
        (SystemColor.InactiveCaptionText, "inactiveCaptionText"),
        (SystemColor.ButtonHighlight, "btnHighlight"),
        (SystemColor.ThreeDDarkShadow, "3dDkShadow"),
        (SystemColor.ThreeDLight, "3dLight"),
        (SystemColor.InfoText, "infoText"),
        (SystemColor.InfoBackground, "infoBk"),
        (SystemColor.HotLight, "hotLight"),
        (SystemColor.GradientActiveCaption, "gradientActiveCaption"),
        (SystemColor.GradientInactiveCaption, "gradientInactiveCaption"),
        (SystemColor.MenuHighlight, "menuHighlight"),
        (SystemColor.MenuBar, "menuBar"),
    ];

    private static readonly string[] s_notTokens =
    [
        string.Empty,
        " ",
        "accent",
        "accent0",
        "accent7",
        "accent10",
        "accent1 ",
        " accent1",
        "accent1\0",
        "\0accent1",
        "bg",
        "bg3",
        "dk",
        "lt3",
        "window ",
        "scrollbar",
        "btnfacee",
        "3d",
        "3dDkShadow2",
        "ａccent1",
        "accent1é",
        "0",
    ];

    [TestMethod]
    [Requirement("FR-CORE-137")]
    public void SchemeColor_Members_AreTheSeventeenTokensPlusUnknown()
    {
        SchemeColor[] members = Enum.GetValues<SchemeColor>();

        Assert.HasCount(18, members);
        Assert.AreEqual(17, s_schemeColors.Length);
        Assert.AreEqual(17, ColorTokens.SchemeColorCount);
        Assert.AreEqual(17, (int)SchemeColor.Unknown);
        for (int i = 0; i < s_schemeColors.Length; i++)
        {
            Assert.AreEqual(i, (int)s_schemeColors[i].Color, s_schemeColors[i].Token);
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-138")]
    public void SystemColor_Members_AreTheThirtyTokensPlusUnknown()
    {
        SystemColor[] members = Enum.GetValues<SystemColor>();

        Assert.HasCount(31, members);
        Assert.AreEqual(30, s_systemColors.Length);
        Assert.AreEqual(30, ColorTokens.SystemColorCount);
        Assert.AreEqual(30, (int)SystemColor.Unknown);
        for (int i = 0; i < s_systemColors.Length; i++)
        {
            Assert.AreEqual(i, (int)s_systemColors[i].Color, s_systemColors[i].Token);
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-140")]
    public void GetSchemeToken_EveryMember_ReturnsTheExactToken()
    {
        foreach ((SchemeColor color, string token) in s_schemeColors)
        {
            Assert.AreEqual(token, ColorTokens.GetSchemeToken(color));
            Assert.AreSame(ColorTokens.GetSchemeToken(color), ColorTokens.GetSchemeToken(color));
            Assert.IsTrue(ColorTokens.GetSchemeTokenUtf8(color).SequenceEqual(Encoding.UTF8.GetBytes(token)), token);
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-140")]
    public void GetSystemToken_EveryMember_ReturnsTheExactToken()
    {
        foreach ((SystemColor color, string token) in s_systemColors)
        {
            Assert.AreEqual(token, ColorTokens.GetSystemToken(color));
            Assert.AreSame(ColorTokens.GetSystemToken(color), ColorTokens.GetSystemToken(color));
            Assert.IsTrue(ColorTokens.GetSystemTokenUtf8(color).SequenceEqual(Encoding.UTF8.GetBytes(token)), token);
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-140")]
    public void GetSchemeColor_EveryToken_RoundTripsFromUtf16AndUtf8()
    {
        foreach ((SchemeColor color, string token) in s_schemeColors)
        {
            Assert.AreEqual(color, ColorTokens.GetSchemeColor(token.AsSpan()), token);
            Assert.AreEqual(color, ColorTokens.GetSchemeColor(Encoding.UTF8.GetBytes(token)), token);

            // The table does not depend on where the token sits in a larger buffer.
            string padded = "xx" + token + "yy";
            Assert.AreEqual(color, ColorTokens.GetSchemeColor(padded.AsSpan(2, token.Length)), token);
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-140")]
    public void GetSystemColor_EveryToken_RoundTripsFromUtf16AndUtf8()
    {
        foreach ((SystemColor color, string token) in s_systemColors)
        {
            Assert.AreEqual(color, ColorTokens.GetSystemColor(token.AsSpan()), token);
            Assert.AreEqual(color, ColorTokens.GetSystemColor(Encoding.UTF8.GetBytes(token)), token);

            string padded = "xx" + token + "yy";
            Assert.AreEqual(color, ColorTokens.GetSystemColor(padded.AsSpan(2, token.Length)), token);
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-140")]
    public void Tokens_AreDistinctAndAscii()
    {
        Assert.HasCount(17, s_schemeColors.Select(entry => entry.Token).Distinct(StringComparer.Ordinal).ToArray());
        Assert.HasCount(30, s_systemColors.Select(entry => entry.Token).Distinct(StringComparer.Ordinal).ToArray());
        foreach (string token in s_schemeColors.Select(entry => entry.Token).Concat(s_systemColors.Select(entry => entry.Token)))
        {
            Assert.IsTrue(token.All(char.IsAscii), token);
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-140")]
    public void Lookup_WrongCase_IsUnknown()
    {
        foreach ((SchemeColor _, string token) in s_schemeColors)
        {
            string upper = token.ToUpperInvariant();
            string capitalized = char.ToUpperInvariant(token[0]) + token[1..];
            foreach (string variant in new[] { upper, capitalized }.Where(variant => variant != token))
            {
                Assert.AreEqual(SchemeColor.Unknown, ColorTokens.GetSchemeColor(variant.AsSpan()), variant);
                Assert.AreEqual(SchemeColor.Unknown, ColorTokens.GetSchemeColor(Encoding.UTF8.GetBytes(variant)), variant);
            }
        }

        foreach ((SystemColor _, string token) in s_systemColors)
        {
            string upper = token.ToUpperInvariant();
            string capitalized = char.ToUpperInvariant(token[0]) + token[1..];
            foreach (string variant in new[] { upper, capitalized }.Where(variant => variant != token))
            {
                Assert.AreEqual(SystemColor.Unknown, ColorTokens.GetSystemColor(variant.AsSpan()), variant);
                Assert.AreEqual(SystemColor.Unknown, ColorTokens.GetSystemColor(Encoding.UTF8.GetBytes(variant)), variant);
            }
        }

        Assert.AreEqual(SchemeColor.Unknown, ColorTokens.GetSchemeColor("Accent1".AsSpan()));
        Assert.AreEqual(SchemeColor.Unknown, ColorTokens.GetSchemeColor("folhlink".AsSpan()));
        Assert.AreEqual(SystemColor.Unknown, ColorTokens.GetSystemColor("3DDkShadow".AsSpan()));
    }

    [TestMethod]
    [Requirement("FR-CORE-140")]
    public void Lookup_NotATokenOfTheEnumeration_IsUnknown()
    {
        foreach (string text in s_notTokens)
        {
            Assert.AreEqual(SchemeColor.Unknown, ColorTokens.GetSchemeColor(text.AsSpan()), text);
            Assert.AreEqual(SchemeColor.Unknown, ColorTokens.GetSchemeColor(Encoding.UTF8.GetBytes(text)), text);
            Assert.AreEqual(SystemColor.Unknown, ColorTokens.GetSystemColor(text.AsSpan()), text);
            Assert.AreEqual(SystemColor.Unknown, ColorTokens.GetSystemColor(Encoding.UTF8.GetBytes(text)), text);
        }

        // A token of the other enumeration is not a token of this one.
        Assert.AreEqual(SchemeColor.Unknown, ColorTokens.GetSchemeColor("window".AsSpan()));
        Assert.AreEqual(SystemColor.Unknown, ColorTokens.GetSystemColor("accent1".AsSpan()));
        Assert.AreEqual(SystemColor.Unknown, ColorTokens.GetSystemColor("bg1".AsSpan()));
    }

    [TestMethod]
    [Requirement("FR-CORE-140")]
    public void Lookup_EmptyAndDefaultSpans_AreUnknown()
    {
        Assert.AreEqual(SchemeColor.Unknown, ColorTokens.GetSchemeColor(default(ReadOnlySpan<char>)));
        Assert.AreEqual(SchemeColor.Unknown, ColorTokens.GetSchemeColor(default(ReadOnlySpan<byte>)));
        Assert.AreEqual(SystemColor.Unknown, ColorTokens.GetSystemColor(default(ReadOnlySpan<char>)));
        Assert.AreEqual(SystemColor.Unknown, ColorTokens.GetSystemColor(default(ReadOnlySpan<byte>)));
    }

    [TestMethod]
    [Requirement("FR-CORE-140")]
    public void GetToken_UnknownOrUndefinedMember_ThrowsArgumentOutOfRangeException()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => ColorTokens.GetSchemeToken(SchemeColor.Unknown));
        Assert.Throws<ArgumentOutOfRangeException>(() => ColorTokens.GetSchemeToken((SchemeColor)18));
        Assert.Throws<ArgumentOutOfRangeException>(() => ColorTokens.GetSchemeToken((SchemeColor)(-1)));
        Assert.Throws<ArgumentOutOfRangeException>(() => ColorTokens.GetSchemeTokenUtf8(SchemeColor.Unknown));
        Assert.Throws<ArgumentOutOfRangeException>(() => ColorTokens.GetSystemToken(SystemColor.Unknown));
        Assert.Throws<ArgumentOutOfRangeException>(() => ColorTokens.GetSystemToken((SystemColor)31));
        Assert.Throws<ArgumentOutOfRangeException>(() => ColorTokens.GetSystemToken((SystemColor)(-1)));
        Assert.Throws<ArgumentOutOfRangeException>(() => ColorTokens.GetSystemTokenUtf8(SystemColor.Unknown));
    }

    [TestMethod]
    [Requirement("FR-CORE-140")]
    public void Lookups_RepeatedCalls_AllocateNothing()
    {
        // The UTF-8 literals live in the assembly; the UTF-16 tokens are the ones the table returns.
        ReadOnlySpan<byte> utf8Accent = "accent4"u8;
        ReadOnlySpan<byte> utf8Window = "windowText"u8;
        ReadOnlySpan<byte> utf8Missing = "Accent4"u8;

        // Warm up so that JIT and static initialization are not measured.
        int mismatches = Exercise(utf8Accent, utf8Window, utf8Missing);

        // The runtime recompiles hot methods while a busy process runs, which can charge bytes to one measurement; a lookup that allocates does so in all of them.
        long allocated = long.MaxValue;
        for (int attempt = 0; attempt < 5 && allocated != 0; attempt++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 1000; i++)
            {
                mismatches += Exercise(utf8Accent, utf8Window, utf8Missing);
            }

            allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        }

        Assert.AreEqual(0L, allocated);
        Assert.AreEqual(0, mismatches);
    }

    // Counts wrong results instead of asserting, because assertion helpers may box their arguments.
    private static int Exercise(ReadOnlySpan<byte> utf8Accent, ReadOnlySpan<byte> utf8Window, ReadOnlySpan<byte> utf8Missing)
    {
        int mismatches = 0;
        for (int i = 0; i < ColorTokens.SchemeColorCount; i++)
        {
            var color = (SchemeColor)i;
            mismatches += ColorTokens.GetSchemeColor(ColorTokens.GetSchemeToken(color).AsSpan()) == color ? 0 : 1;
            mismatches += ColorTokens.GetSchemeColor(ColorTokens.GetSchemeTokenUtf8(color)) == color ? 0 : 1;
        }

        for (int i = 0; i < ColorTokens.SystemColorCount; i++)
        {
            var color = (SystemColor)i;
            mismatches += ColorTokens.GetSystemColor(ColorTokens.GetSystemToken(color).AsSpan()) == color ? 0 : 1;
            mismatches += ColorTokens.GetSystemColor(ColorTokens.GetSystemTokenUtf8(color)) == color ? 0 : 1;
        }

        mismatches += ColorTokens.GetSchemeColor(utf8Accent) == SchemeColor.Accent4 ? 0 : 1;
        mismatches += ColorTokens.GetSystemColor(utf8Window) == SystemColor.WindowText ? 0 : 1;
        mismatches += ColorTokens.GetSchemeColor(utf8Missing) == SchemeColor.Unknown ? 0 : 1;
        mismatches += ColorTokens.GetSystemColor("Missing".AsSpan()) == SystemColor.Unknown ? 0 : 1;
        return mismatches;
    }
}

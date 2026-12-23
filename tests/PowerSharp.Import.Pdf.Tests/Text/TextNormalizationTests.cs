// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Import.Pdf.Tests.Fixtures;
using PowerSharp.Import.Pdf.Text;
using PowerSharp.Testing;

namespace PowerSharp.Import.Pdf.Tests.Text;

/// <summary>Tests of <see cref="TextNormalization"/> (T31.13.05).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class TextNormalizationTests
{
    private static IReadOnlyList<NormalizedText> Normalize(string content, int approximated = 0)
    {
        using PdfContentRun run = TextRun.Open($"BT /F 10 Tf {content} ET");
        IReadOnlyList<NormalizedText> texts = TextNormalization.Normalize(run.Page.Marks, run.Document.Store.Guard);
        Assert.AreEqual(approximated, run.Document.Count("PS3120"));
        return texts;
    }

    [TestMethod]
    [Requirement("FR-IMP-227")]
    [DataRow("(AB) Tj 1 0 0 1 0.3 0 Tm (AB) Tj 1 0 0 1 0.6 0 Tm (AB) Tj", "True", DisplayName = "Three times")]
    [DataRow("(AB) Tj 0 -20 Td (C) Tj 1 0 0 1 0.3 0 Tm (AB) Tj 0 -20 Td (C) Tj", "True True", DisplayName = "A paragraph twice")]
    [DataRow("(AB) Tj 1 0 0 1 1.1 0 Tm (AB) Tj", "False False", DisplayName = "Too far away")]
    [DataRow("(AB) Tj 1 0 0 rg 1 0 0 1 0.3 0 Tm (AB) Tj", "False False", DisplayName = "Another color: a shadow")]
    [DataRow("(AB) Tj 1 0 0 1 0.3 0 Tm (AC) Tj", "False False", DisplayName = "Other glyphs")]
    [DataRow("(AB) Tj 1 0 0 1.1 0.3 0 Tm (AB) Tj", "False False", DisplayName = "Another size")]
    public void RepeatedText_IsBold(string content, string expected)
    {
        Assert.AreEqual(expected, string.Join(' ', Normalize(content).Select(static text => text.IsBold)));
    }

    [TestMethod]
    [Requirement("FR-IMP-228")]
    [DataRow("(AB) Tj", 0d)]
    [DataRow("1 Tc (AB) Tj", 1d)]
    [DataRow("120 Tz (AB) Tj", 1.1)]
    [DataRow("80 Tz 1 Tc (AB) Tj", -0.3)]
    [DataRow("2 0 0 1 0 0 Tm (AB) Tj", 5.5)]
    public void Stretching_BecomesSpacingOfTheSameWidth(string content, double expected)
    {
        // A and B are 11 units wide together. At 120 % they are 13.2, so each gets 1.1 more; at 80 % 8.8, and the spacing of 1 is 0.8.
        NormalizedText text = Normalize(content).Single();
        Assert.AreEqual(expected, text.CharacterSpacing, 1e-9);
        Assert.AreEqual(text.Mark.Glyphs.Sum(static g => g.Advance.X), 11 + (2 * text.CharacterSpacing), 1e-9);
    }

    [TestMethod]
    [Requirement("FR-IMP-228")]
    [DataRow(0, false, 0)]
    [DataRow(4, false, 1)]
    [DataRow(6, true, 0)]
    [DataRow(19, true, 0)]
    [DataRow(21, false, 1)]
    [DataRow(-12, false, 1)]
    public void Shear_BecomesItalicBetween5And20Degrees(int degrees, bool isItalic, int approximated)
    {
        string lean = FormattableString.Invariant($"{Math.Tan(degrees * Math.PI / 180):0.########}");
        Assert.AreEqual(isItalic, Normalize($"1 0 {lean} 1 0 0 Tm (A) Tj", approximated).Single().IsItalic);
    }
}

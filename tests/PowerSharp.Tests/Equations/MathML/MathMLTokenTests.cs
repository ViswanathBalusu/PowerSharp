// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Equations;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Equations.MathML;

/// <summary>
/// Tests of the token classification of the MathML writer (T19.09.02, FR-MTH-140, chapter 19 section 6.5.2). The expected tokens are
/// written out by hand from the rules of the section and from the Unicode math classes of the characters (UTR #25, MathClass.txt).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-MTH-140")]
public sealed class MathMLTokenTests
{
    private const string Ns = "http://www.w3.org/1998/Math/MathML";
    private const string InlineOpen = "<math xmlns=\"" + Ns + "\" display=\"inline\">";
    private const string Close = "</math>";

    // ---- Helpers ----

    private static MathRun R(string text, Action<MathRunProperties>? configure = null)
    {
        var run = new MathRun(text);
        configure?.Invoke(run.Properties);
        return run;
    }

    // One token as element[attribute=value]:text, tokens joined by a space.
    private static string Tokens(MathRun run)
    {
        var tokens = new List<MathMLToken>();
        MathMLTokens.Tokenize(run, tokens);
        var builder = new StringBuilder();
        foreach (MathMLToken token in tokens)
        {
            if (builder.Length > 0)
            {
                builder.Append(' ');
            }

            builder.Append(token.Element);
            if (token.AttributeName is not null)
            {
                builder.Append('[').Append(token.AttributeName).Append('=').Append(token.AttributeValue).Append(']');
            }

            builder.Append(':').Append(token.Text);
        }

        return builder.ToString();
    }

    private static string Tokens(string text, Action<MathRunProperties>? configure = null)
    {
        return Tokens(R(text, configure));
    }

    private static string Inline(params MathNode[] nodes)
    {
        var zone = new MathZone();
        foreach (MathNode node in nodes)
        {
            zone.Add(node);
        }

        return MathMLWriter.Write(zone);
    }

    // ---- Numbers ----

    [TestMethod]
    public void Digits_AreOneNumber()
    {
        Assert.AreEqual("mn:12", Tokens("12"));
    }

    [TestMethod]
    public void InnerDecimalPoint_IsPartOfTheNumber()
    {
        Assert.AreEqual("mn:3.14", Tokens("3.14"));
    }

    [TestMethod]
    public void DecimalPoint_AtTheEndOrStart_IsAnOperator()
    {
        Assert.AreEqual("mn:3 mo:.", Tokens("3."));
        Assert.AreEqual("mo:. mn:5", Tokens(".5"));
    }

    [TestMethod]
    public void Comma_BetweenDigits_SeparatesTwoNumbers()
    {
        // The comma is punctuation (class P), not a decimal point.
        Assert.AreEqual("mn:1 mo:, mn:5", Tokens("1,5"));
    }

    [TestMethod]
    public void NumberThenLetter_AreTwoTokens()
    {
        Assert.AreEqual("mn:2 mi:x", Tokens("2x"));
        Assert.AreEqual("mi:x mn:2", Tokens("x2"));
    }

    [TestMethod]
    public void MathematicalDigits_AreNumbers()
    {
        // U+1D7CF and U+1D7D0 are MATHEMATICAL BOLD DIGIT ONE and TWO: category Nd.
        Assert.AreEqual("mn:\U0001D7CF\U0001D7D0", Tokens("\U0001D7CF\U0001D7D0"));
    }

    [TestMethod]
    public void VeryLongNumber_IsOneToken()
    {
        string digits = new('7', 100_000);

        Assert.AreEqual("mn:" + digits, Tokens(digits));
    }

    // ---- Letters ----

    [TestMethod]
    public void EachLetter_IsItsOwnIdentifier()
    {
        Assert.AreEqual("mi:x mi:y mi:z", Tokens("xyz"));
    }

    [TestMethod]
    public void MathematicalAlphanumericLetters_AreIdentifiersUnchanged()
    {
        // U+1D41A is MATHEMATICAL BOLD SMALL A, U+1D44E MATHEMATICAL ITALIC SMALL A, U+210E PLANCK CONSTANT.
        Assert.AreEqual("mi:\U0001D41A mi:\U0001D44E mi:ℎ", Tokens("\U0001D41A\U0001D44Eℎ"));
    }

    [TestMethod]
    public void LetterOutsideTheBasicPlane_IsOneIdentifier()
    {
        // U+10400 DESERET CAPITAL LETTER LONG I is a surrogate pair.
        Assert.AreEqual("mi:\U00010400", Tokens("\U00010400"));
    }

    [TestMethod]
    public void CombiningMarks_StayWithTheirBase()
    {
        Assert.AreEqual("mi:x̂ mi:y", Tokens("x̂y"));
        Assert.AreEqual("mn:1́", Tokens("1́"));
        Assert.AreEqual("mo:≠", Tokens("≠"));
    }

    [TestMethod]
    public void CombiningMark_WithoutABase_IsAnIdentifier()
    {
        Assert.AreEqual("mi:̂", Tokens("̂"));
        Assert.AreEqual("mspace[width=0.25em]: mi:̂", Tokens(" ̂"));
    }

    [TestMethod]
    public void InvisibleFormatCharacter_StaysWithTheCharacterBefore()
    {
        // U+200B ZERO WIDTH SPACE is a format character (category Cf) and not an operator (math class S).
        Assert.AreEqual("mi:a​ mi:b", Tokens("a​b"));
    }

    [TestMethod]
    public void FunctionApplication_IsAnOperator_NotAMark()
    {
        // U+2061 is a format character (category Cf), but its math class is B: it is an mo of its own.
        Assert.AreEqual("mi:f mo:⁡ mi:x", Tokens("f⁡x"));
    }

    // ---- Function names and upright runs ----

    [TestMethod]
    [DataRow("sin")]
    [DataRow("arcsinh")]
    [DataRow("lim")]
    [DataRow("Pr")]
    [DataRow("max")]
    public void StandardFunctionName_IsOneIdentifier(string name)
    {
        Assert.AreEqual("mi:" + name, Tokens(name));
    }

    [TestMethod]
    public void FunctionName_NextToOtherCharacters_IsFoundInItsLetterSequence()
    {
        Assert.AreEqual("mi:sin mo:( mi:x mo:)", Tokens("sin(x)"));
        Assert.AreEqual("mn:2 mi:cos", Tokens("2cos"));
    }

    [TestMethod]
    public void LetterSequence_ThatIsNotAFunctionName_IsSplit()
    {
        // "sinx" is not a function name, and neither is "Sin": the name list is case-sensitive.
        Assert.AreEqual("mi:s mi:i mi:n mi:x", Tokens("sinx"));
        Assert.AreEqual("mi:S mi:i mi:n", Tokens("Sin"));
    }

    [TestMethod]
    public void LiteralRun_DoesNotRecogniseFunctionNames()
    {
        Assert.AreEqual("mi:s mi:i mi:n", Tokens("sin", static p => p.Literal = true));
    }

    [TestMethod]
    public void RunInAFunctionName_IsOneIdentifier_WhateverItsLetters()
    {
        var function = new MathFunction();
        function.Name.Add(R("Tr"));
        function.Base.Add(R("A"));

        Assert.AreEqual(InlineOpen + "<mrow><mi>Tr</mi><mo>⁡</mo><mi>A</mi></mrow>" + Close, Inline(function));
    }

    [TestMethod]
    public void RunInTheBaseOfAFunction_IsNotAFunctionName()
    {
        var function = new MathFunction();
        function.Name.Add(R("f"));
        function.Base.Add(R("Tr"));

        Assert.AreEqual(InlineOpen + "<mrow><mi>f</mi><mo>⁡</mo><mrow><mi>T</mi><mi>r</mi></mrow></mrow>" + Close, Inline(function));
    }

    [TestMethod]
    public void UprightRun_IsOneIdentifierPerLetterSequence()
    {
        Assert.AreEqual("mi:abc mn:2 mi:de", Tokens("abc2de", static p => p.Style = MathStyle.Plain));
    }

    [TestMethod]
    public void UprightRun_OfOneLetter_KeepsItUpright()
    {
        // A single-letter mi would be set in math italic by MathML Core.
        Assert.AreEqual("mi[mathvariant=normal]:d", Tokens("d", static p => p.Style = MathStyle.Plain));
        Assert.AreEqual("mi[mathvariant=normal]:α", Tokens("α", static p => p.Style = MathStyle.Plain));
    }

    [TestMethod]
    public void UprightRun_OfALetterThatCoreDoesNotItalicise_NeedsNoAttribute()
    {
        // U+05D0 HEBREW LETTER ALEF; U+0302 makes the identifier two code points, which Core leaves alone.
        Assert.AreEqual("mi:א", Tokens("א", static p => p.Style = MathStyle.Plain));
        Assert.AreEqual("mi:x̂", Tokens("x̂", static p => p.Style = MathStyle.Plain));
    }

    [TestMethod]
    public void UpperCaseGreek_WithoutAStyle_IsUpright_AndOtherLettersAreNot()
    {
        // The TeX convention of section 6.6.3: upper-case Greek upright, Latin and lower-case Greek italic (by MathML Core itself).
        Assert.AreEqual("mi[mathvariant=normal]:Δ", Tokens("Δ"));
        Assert.AreEqual("mi[mathvariant=normal]:Ω", Tokens("Ω"));
        Assert.AreEqual("mi:π", Tokens("π"));
        Assert.AreEqual("mi:α", Tokens("α"));
        Assert.AreEqual("mi:X", Tokens("X"));
    }

    // ---- Styled letters ----

    [TestMethod]
    public void BoldStyle_WritesBoldLettersAndDigits()
    {
        // Bold capital A is U+1D400, bold small a is U+1D41A, bold digit one is U+1D7CF.
        Assert.AreEqual("mi:\U0001D400 mi:\U0001D41A mn:\U0001D7CF", Tokens("Aa1", static p => p.Style = MathStyle.Bold));
    }

    [TestMethod]
    public void ItalicStyle_WritesItalicLetters_AndTheLetterlikeHoles()
    {
        // Italic small x is U+1D465; italic small h is not in the block and is U+210E.
        Assert.AreEqual("mi:\U0001D465 mi:ℎ", Tokens("xh", static p => p.Style = MathStyle.Italic));
    }

    [TestMethod]
    public void BoldItalicStyle_WritesBoldItalicLetters()
    {
        Assert.AreEqual("mi:\U0001D499", Tokens("x", static p => p.Style = MathStyle.BoldItalic));
    }

    [TestMethod]
    public void Alphabets_WriteTheirLetters()
    {
        Assert.AreEqual("mi:ℬ", Tokens("B", static p => p.Script = MathScript.Script));
        Assert.AreEqual("mi:ℭ", Tokens("C", static p => p.Script = MathScript.Fraktur));
        Assert.AreEqual("mi:ℝ mn:\U0001D7D9", Tokens("R1", static p => p.Script = MathScript.DoubleStruck));
        Assert.AreEqual("mi:\U0001D5BA", Tokens("a", static p => p.Script = MathScript.SansSerif));
        Assert.AreEqual("mi:\U0001D670", Tokens("A", static p => p.Script = MathScript.Monospace));
    }

    [TestMethod]
    public void StyledLetters_NeedNoUprightAttribute()
    {
        Assert.AreEqual("mi:\U0001D41A", Tokens("a", static p => p.Style = MathStyle.Bold));
    }

    [TestMethod]
    public void FunctionName_InABoldRun_IsOneIdentifierOfBoldLetters()
    {
        // Bold small s, i, n are U+1D42C, U+1D422, U+1D427.
        Assert.AreEqual("mi:\U0001D42C\U0001D422\U0001D427", Tokens("sin", static p => p.Style = MathStyle.Bold));
    }

    [TestMethod]
    public void UnknownStyle_ChangesNothing()
    {
        Assert.AreEqual("mi:x", Tokens("x", static p => p.SetStyleFromToken("zz")));
    }

    [TestMethod]
    public void Style_DoesNotChangeOperatorsOrSpaces()
    {
        Assert.AreEqual("mo:+ mspace[width=0.25em]:", Tokens("+ ", static p => p.Style = MathStyle.Bold));
    }

    // ---- Operators ----

    [TestMethod]
    [DataRow("+")]
    [DataRow("=")]
    [DataRow("<")]
    [DataRow("(")]
    [DataRow(")")]
    [DataRow("[")]
    [DataRow("|")]
    [DataRow(",")]
    [DataRow(";")]
    [DataRow("/")]
    [DataRow("!")]
    [DataRow("×")]
    [DataRow("−")]
    [DataRow("→")]
    [DataRow("∑")]
    [DataRow("∫")]
    [DataRow("∇")]
    [DataRow("⋯")]
    public void CharacterOfAnOperatorClass_IsAnOperator(string character)
    {
        Assert.AreEqual("mo:" + character, Tokens(character));
    }

    [TestMethod]
    public void HyphenMinus_IsAnOperator()
    {
        Assert.AreEqual("mi:a mo:- mi:b", Tokens("a-b"));
    }

    [TestMethod]
    [DataRow("%")]
    [DataRow("#")]
    [DataRow("&")]
    [DataRow("@")]
    [DataRow("^")]
    [DataRow("∞")]
    [DataRow("∂")]
    [DataRow("°")]
    [DataRow("…")]
    [DataRow("′")]
    public void CharacterOfAnOrdinaryClass_IsAnIdentifier(string character)
    {
        Assert.AreEqual("mi:" + character, Tokens(character));
    }

    [TestMethod]
    public void EachOperatorCharacter_IsItsOwnToken()
    {
        Assert.AreEqual("mi:a mo:≤ mn:3 mo:+ mo:− mi:b", Tokens("a≤3+−b"));
    }

    // ---- Spaces ----

    [TestMethod]
    [DataRow(" ", "0.25em")]
    [DataRow(" ", "0.25em")]
    [DataRow(" ", "0.1667em")]
    [DataRow(" ", "0.2222em")]
    [DataRow(" ", "0.2778em")]
    [DataRow(" ", "1em")]
    [DataRow(" ", "0.5em")]
    [DataRow(" ", "0.0556em")]
    public void SpaceCharacter_IsAnMspaceWithItsWidth(string space, string width)
    {
        Assert.AreEqual("mi:a mspace[width=" + width + "]: mi:b", Tokens("a" + space + "b"));
    }

    [TestMethod]
    public void EachSpaceCharacter_IsItsOwnMspace()
    {
        Assert.AreEqual("mspace[width=0.1667em]: mspace[width=1em]:", Tokens("  "));
    }

    // ---- Normal text ----

    [TestMethod]
    public void NormalTextRun_IsOneMtext_WithItsTextUnchanged()
    {
        Assert.AreEqual("mtext:if x > 0, 12 sin", Tokens("if x > 0, 12 sin", static p => p.NormalText = true));
    }

    [TestMethod]
    public void NormalTextRun_IgnoresTheLetterStyle()
    {
        Assert.AreEqual("mtext:abc", Tokens("abc", static p =>
        {
            p.NormalText = true;
            p.Style = MathStyle.Bold;
        }));
    }

    [TestMethod]
    public void NormalTextRun_OfSpacesOnly_IsOneMspacePerSpace()
    {
        Assert.AreEqual("mspace[width=0.25em]: mspace[width=0.25em]:", Tokens("  ", static p => p.NormalText = true));
    }

    [TestMethod]
    public void EmptyRun_HasNoTokens()
    {
        Assert.AreEqual(string.Empty, Tokens(string.Empty));
        Assert.AreEqual(string.Empty, Tokens(string.Empty, static p => p.NormalText = true));
    }

    // ---- In the writer ----

    [TestMethod]
    public void Writer_WritesMspaceAsAnEmptyElementWithAWidth()
    {
        Assert.AreEqual(InlineOpen + "<mi>a</mi><mspace width=\"0.1667em\" /><mi>b</mi>" + Close, Inline(R("a b")));
    }

    [TestMethod]
    public void Writer_WritesTheUprightAttribute()
    {
        Assert.AreEqual(InlineOpen + "<mi mathvariant=\"normal\">d</mi>" + Close, Inline(R("d", static p => p.Style = MathStyle.Plain)));
    }

    [TestMethod]
    public void Writer_WritesNormalTextAsMtext()
    {
        Assert.AreEqual(InlineOpen + "<mtext>for all</mtext>" + Close, Inline(R("for all", static p => p.NormalText = true)));
    }

    [TestMethod]
    public void Argument_OfOneRunThatIsOneToken_IsNotWrapped()
    {
        var fraction = new MathFraction();
        fraction.Numerator.Add(R("sin"));
        fraction.Denominator.Add(R("12"));

        Assert.AreEqual(InlineOpen + "<mfrac><mi>sin</mi><mn>12</mn></mfrac>" + Close, Inline(fraction));
    }

    [TestMethod]
    public void Argument_OfOneRunThatIsSeveralTokens_IsWrapped()
    {
        var fraction = new MathFraction();
        fraction.Numerator.Add(R("2x"));
        fraction.Denominator.Add(R("a b"));

        string expected = InlineOpen + "<mfrac><mrow><mn>2</mn><mi>x</mi></mrow>"
            + "<mrow><mi>a</mi><mspace width=\"0.25em\" /><mi>b</mi></mrow></mfrac>" + Close;
        Assert.AreEqual(expected, Inline(fraction));
    }

    [TestMethod]
    public void Writer_OutputIsTheSameForAClone()
    {
        MathRun run = R("a+2.5 Ω sin x̂", static p => p.Style = MathStyle.Bold);

        Assert.AreEqual(Inline(run), Inline(run.Clone()));
    }
}

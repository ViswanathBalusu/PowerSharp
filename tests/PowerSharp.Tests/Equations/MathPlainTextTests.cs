// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Equations;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Equations;

/// <summary>Plain-text and accessible-text forms of math (T19.11.02, FR-MTH-162, FR-MTH-163).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-MTH-162")]
[Requirement("FR-MTH-163")]
public sealed class MathPlainTextTests
{
    private const string LatexStub = "<latex>";

    private static MathZone Fraction()
    {
        return MathBuilder.Zone(MathBuilder.Fraction("a", "b"));
    }

    private static MathZone Square()
    {
        return MathBuilder.Zone(MathBuilder.Sup("x", "2"));
    }

    private static T Zero<T>()
        where T : struct
    {
        return default;
    }

    private static string FakeLatex(MathContent content)
    {
        return LatexStub;
    }

    /// <summary>The result of a call as text: the string, or the type of the exception it threw, so that two calls compare either way.</summary>
    private static string Outcome(Func<string> call)
    {
        try
        {
            return call();
        }
        catch (InvalidOperationException)
        {
            return "InvalidOperationException";
        }
    }

    // ---- Plain text ----

    [TestMethod]
    public void PlainText_DefaultsToUnicodeMath()
    {
        Assert.AreEqual("a/b", MathPlainText.GetPlainText(Fraction()));
        Assert.AreEqual("x^2", MathPlainText.GetPlainText(Square()));
    }

    [TestMethod]
    public void PlainText_LinearModeEqualsTheDefault()
    {
        Assert.AreEqual(MathPlainText.GetPlainText(Fraction()), MathPlainText.GetPlainText(Fraction(), MathTextMode.Linear));
    }

    [TestMethod]
    public void PlainText_DisplayMathWithSeveralZonesIsAnEquationArray()
    {
        MathParagraph display = MathBuilder.Display(MathBuilder.Zone(MathBuilder.Text("a")), MathBuilder.Zone(MathBuilder.Text("b")));

        Assert.AreEqual("█(a@b)", MathPlainText.GetPlainText(display));
    }

    [TestMethod]
    public void PlainText_LatexModeUsesTheLatexWriter()
    {
        Assert.AreEqual(LatexStub, MathPlainText.GetPlainText(Fraction(), MathTextMode.Latex, FakeLatex));
    }

    [TestMethod]
    public void PlainText_NoneModeIsEmptyAndDoesNotCallAnyWriter()
    {
        string text = MathPlainText.GetPlainText(Fraction(), MathTextMode.None, static _ => throw new AssertFailedException("The LaTeX writer must not run."));

        Assert.AreEqual(string.Empty, text);
        Assert.AreEqual(string.Empty, MathPlainText.GetPlainText(Fraction(), MathTextMode.None));
    }

    [TestMethod]
    public void PlainText_EmptyZoneIsEmpty()
    {
        Assert.AreEqual(string.Empty, MathPlainText.GetPlainText(new MathZone()));
    }

    [TestMethod]
    public void PlainText_UnicodeMathPathNeverCallsTheLatexWriter()
    {
        string text = MathPlainText.GetPlainText(Square(), MathTextMode.Linear, static _ => throw new AssertFailedException("The LaTeX writer must not run."));

        Assert.AreEqual("x^2", text);
    }

    [TestMethod]
    public void PlainText_RejectsNullContentAndUndefinedModes()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => MathPlainText.GetPlainText(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => MathPlainText.GetPlainText(null!, MathTextMode.Linear));
        Assert.ThrowsExactly<ArgumentNullException>(() => MathPlainText.GetPlainText(Fraction(), MathTextMode.Latex, null!));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => MathPlainText.GetPlainText(Fraction(), (MathTextMode)3));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => MathPlainText.GetPlainText(Fraction(), (MathTextMode)(-1)));
    }

    [TestMethod]
    public void PlainText_IsTheSameForInlineAndDisplayMath()
    {
        MathParagraph display = MathBuilder.Display(Fraction());

        Assert.AreEqual(MathPlainText.GetPlainText(Fraction()), MathPlainText.GetPlainText(display));
    }

    // ---- Accessible text ----

    [TestMethod]
    public void AccessibleText_DefaultsToLatex()
    {
        // Until the LaTeX writer exists, both calls fail the same way; afterwards both return the same LaTeX.
        Assert.AreEqual(
            Outcome(() => MathPlainText.GetAccessibleText(Fraction(), MathAccessibleTextForm.Latex)),
            Outcome(() => MathPlainText.GetAccessibleText(Fraction())));
    }

    [TestMethod]
    public void AccessibleText_LatexFormUsesTheLatexWriter()
    {
        Assert.AreEqual(LatexStub, MathPlainText.GetAccessibleText(Fraction(), MathAccessibleTextForm.Latex, FakeLatex));
    }

    [TestMethod]
    public void AccessibleText_UnicodeMathFormIsTheLinearText()
    {
        Assert.AreEqual("a/b", MathPlainText.GetAccessibleText(Fraction(), MathAccessibleTextForm.UnicodeMath));
        Assert.AreEqual("x^2", MathPlainText.GetAccessibleText(Square(), MathAccessibleTextForm.UnicodeMath, static _ => throw new AssertFailedException("The LaTeX writer must not run.")));
    }

    [TestMethod]
    public void AccessibleText_RejectsNullContentAndUndefinedForms()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => MathPlainText.GetAccessibleText(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => MathPlainText.GetAccessibleText(null!, MathAccessibleTextForm.UnicodeMath));
        Assert.ThrowsExactly<ArgumentNullException>(() => MathPlainText.GetAccessibleText(Fraction(), MathAccessibleTextForm.Latex, null!));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => MathPlainText.GetAccessibleText(Fraction(), (MathAccessibleTextForm)2));
    }

    [TestMethod]
    public void Defaults_PlainTextIsLinearAndAccessibleTextIsLatex()
    {
        // The enum defaults (zero values) are the specified defaults of FR-MTH-162 and FR-MTH-163.
        Assert.AreEqual(MathTextMode.Linear, Zero<MathTextMode>());
        Assert.AreEqual(MathAccessibleTextForm.Latex, Zero<MathAccessibleTextForm>());
    }
}

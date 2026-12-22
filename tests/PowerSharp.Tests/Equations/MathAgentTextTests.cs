// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Equations;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Equations;

/// <summary>Tests of the agent text of equations (T19.07.04, FR-MTH-011).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-MTH-011")]
public sealed class MathAgentTextTests
{
    [TestMethod]
    public void InlineMath_IsBetweenSingleDollars()
    {
        var item = MathItem.FromLatex(@"\frac12");

        Assert.AreEqual(13, item.AgentLength); // $ \frac{1}{2} $
        Assert.AreEqual("$\\frac{1}{2}$", AgentTextOf(item));
    }

    [TestMethod]
    public void DisplayMath_IsBetweenDoubleDollars()
    {
        var item = MathItem.FromLatex("x^2", display: true);

        Assert.AreEqual("$$x^{2}$$", AgentTextOf(item));
        Assert.AreEqual(9, item.AgentLength);
    }

    [TestMethod]
    public void EmptyEquation_IsOneObjectCharacter()
    {
        var item = MathItem.FromLatex(string.Empty);

        Assert.AreEqual(1, item.AgentLength);
        Assert.AreEqual("\uFFFC", AgentTextOf(item));
    }

    private static string AgentTextOf(MathItem item)
    {
        var text = new System.Text.StringBuilder();
        item.AppendAgentText(text);
        return text.ToString();
    }
}

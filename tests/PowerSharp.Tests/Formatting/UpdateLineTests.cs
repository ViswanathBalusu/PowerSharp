// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Formatting.Effective;

namespace PowerSharp.Tests.Formatting;

/// <summary><see cref="ShapeFormat.UpdateLine"/> (T10.06.02).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-FMT-222")]
public sealed class UpdateLineTests
{
    [TestMethod]
    public void TheFunction_ChangesOneMember_AndKeepsTheOthers()
    {
        ShapeFormat format = new FormatDeck().Slide.Format;
        format.UpdateLine(static line => line with { Cap = LineCap.Round });
        format.UpdateLine(static line => line with { Width = Length.FromPoints(2) });

        Assert.AreEqual(LineCap.Round, format.Line!.Cap);
        Assert.AreEqual(new Length(25_400), format.Line.Width);
        Assert.IsNull(format.Line.Fill);
    }

    [TestMethod]
    public void AFunctionThatReturnsNull_ChangesNothing()
    {
        ShapeFormat format = new FormatDeck().Slide.Format;
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => format.UpdateLine(static _ => null!));
        Assert.IsNull(format.Line);
    }
}

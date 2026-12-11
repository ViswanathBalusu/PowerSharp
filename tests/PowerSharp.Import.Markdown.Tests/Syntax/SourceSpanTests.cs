// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Import.Markdown.Syntax;

namespace PowerSharp.Import.Markdown.Tests.Syntax;

[TestClass]
public sealed class SourceSpanTests
{
    [TestMethod]
    public void Constructor_StoresLinesAndColumns()
    {
        SourceSpan span = new(2, 3, 4, 5);

        Assert.AreEqual(2, span.StartLine);
        Assert.AreEqual(3, span.StartColumn);
        Assert.AreEqual(4, span.EndLine);
        Assert.AreEqual(5, span.EndColumn);
        Assert.IsFalse(span.IsNone);
    }

    [TestMethod]
    public void Default_IsNone()
    {
        SourceSpan span = default;

        Assert.IsTrue(span.IsNone);
        Assert.AreEqual(SourceSpan.None, span);
        Assert.AreEqual(0, span.StartLine);
        Assert.IsFalse(span.Contains(1, 1));
        Assert.AreEqual("none", span.ToString());
    }

    [TestMethod]
    public void Constructor_SinglePosition_IsAllowed()
    {
        SourceSpan span = new(1, 1, 1, 1);

        Assert.IsTrue(span.Contains(1, 1));
    }

    [TestMethod]
    [DataRow(0, 1, 1, 1)]
    [DataRow(1, 0, 1, 1)]
    [DataRow(1, 1, 0, 1)]
    [DataRow(1, 1, 1, 0)]
    [DataRow(-1, 1, 1, 1)]
    [DataRow(2, 1, 1, 5)]
    [DataRow(1, 5, 1, 4)]
    public void Constructor_InvalidValues_Throw(int startLine, int startColumn, int endLine, int endColumn)
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new SourceSpan(startLine, startColumn, endLine, endColumn));
    }

    [TestMethod]
    public void Equality_IsByValue()
    {
        Assert.AreEqual(new SourceSpan(1, 2, 3, 4), new SourceSpan(1, 2, 3, 4));
        Assert.AreEqual(new SourceSpan(1, 2, 3, 4).GetHashCode(), new SourceSpan(1, 2, 3, 4).GetHashCode());
        Assert.AreNotEqual(new SourceSpan(1, 2, 3, 4), new SourceSpan(1, 2, 3, 5));
        Assert.IsTrue(new SourceSpan(1, 2, 3, 4) == new SourceSpan(1, 2, 3, 4));
    }

    [TestMethod]
    [DataRow(1, 4, true)]
    [DataRow(1, 3, false)]
    [DataRow(1, 99, true)]
    [DataRow(2, 1, true)]
    [DataRow(3, 9, true)]
    [DataRow(3, 10, true)]
    [DataRow(3, 11, false)]
    [DataRow(4, 1, false)]
    [DataRow(0, 5, false)]
    public void Contains_UsesInclusiveEnds(int line, int column, bool expected)
    {
        SourceSpan span = new(1, 4, 3, 10);

        Assert.AreEqual(expected, span.Contains(line, column));
    }

    [TestMethod]
    public void Union_CoversBothSpans()
    {
        SourceSpan first = new(2, 5, 3, 1);
        SourceSpan second = new(1, 9, 2, 2);

        Assert.AreEqual(new SourceSpan(1, 9, 3, 1), first.Union(second));
        Assert.AreEqual(first.Union(second), second.Union(first));
    }

    [TestMethod]
    public void Union_WithNone_ReturnsTheOtherSpan()
    {
        SourceSpan span = new(2, 5, 3, 1);

        Assert.AreEqual(span, span.Union(SourceSpan.None));
        Assert.AreEqual(span, SourceSpan.None.Union(span));
        Assert.AreEqual(SourceSpan.None, SourceSpan.None.Union(SourceSpan.None));
    }

    [TestMethod]
    public void ToString_IsInvariant()
    {
        Assert.AreEqual("1:2-3:4", new SourceSpan(1, 2, 3, 4).ToString());
    }

    [TestMethod]
    public void IsReadOnlyValueType()
    {
        Assert.IsTrue(typeof(SourceSpan).IsValueType);
        Assert.IsTrue(typeof(SourceSpan).GetProperties().All(p => p.GetSetMethod() is null));
    }
}

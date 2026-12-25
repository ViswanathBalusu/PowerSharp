// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.SmartArt;
using PowerSharp.Testing;

namespace PowerSharp.Tests.SmartArt;

/// <summary>Outline text to node trees (T18.31.05, spec 18 section 6.14).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SMA-265")]
public sealed class OutlineParserTests
{
    [TestMethod]
    [DataRow("- One")]
    [DataRow("* One")]
    [DataRow("\u2022 One")]
    [DataRow("1. One")]
    [DataRow("12) One")]
    [DataRow("a. One")]
    [DataRow("B) One")]
    [DataRow("  \n\nOne  ")]
    public void Marker_IsRemoved(string outline)
    {
        Assert.AreEqual("One", Write(SmartArtNodeSpec.ParseOutline(outline.Trim(' '))));
    }

    [TestMethod]
    [DataRow("-5 degrees")]
    [DataRow("a.m. meeting")]
    [DataRow("*bold*")]
    [DataRow("no. 5")]
    public void SignWithoutASpace_OrLongerLabel_StaysText(string text)
    {
        Assert.AreEqual(text, Write(SmartArtNodeSpec.ParseOutline(text)));
    }

    [TestMethod]
    [DataRow("A\n\tB\n\t\tC\n\tD\nE", "A(B(C) D) E")]
    [DataRow("A\r\n    B\r\n\r\n        C\r\n    D\r\nE", "A(B(C) D) E")]
    [DataRow("A\n  B\n  \tC\nD", "A(B(C)) D")]
    [DataRow("", "")]
    [DataRow(" \r \n", "")]
    public void Indentation_NestsTheNodes(string outline, string expected)
    {
        Assert.AreEqual(expected, Write(SmartArtNodeSpec.ParseOutline(outline)));
    }

    [TestMethod]
    [DataRow("  A", 1)]
    [DataRow("A\n  B\n   C", 3)]
    [DataRow("A\n  B\n      C", 3)]
    [DataRow("A\n\tB\n  C", 3)]
    [DataRow("A\n \tB", 2)]
    [DataRow("A\n\n\t\tB", 3)]
    public void InconsistentIndentation_NamesTheLine(string outline, int line)
    {
        ArgumentException thrown = Assert.ThrowsExactly<ArgumentException>(() => SmartArtNodeSpec.ParseOutline(outline));

        Assert.Contains("line " + line, thrown.Message);
    }

    [TestMethod]
    public void MoreLinesThanADiagramHasNodes_AreRefused()
    {
        _ = Assert.ThrowsExactly<ArgumentException>(() => SmartArtNodeSpec.ParseOutline(string.Concat(Enumerable.Repeat("x\n", 100_000))));
    }

    private static string Write(IReadOnlyList<SmartArtNodeSpec> nodes)
    {
        return string.Join(' ', nodes.Select(static node => node.Children is { } children ? node.Text + "(" + Write(children) + ")" : node.Text));
    }
}

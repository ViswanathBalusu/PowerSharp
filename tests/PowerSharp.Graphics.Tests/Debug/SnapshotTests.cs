// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Graphics.Testing;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;
using Path = System.IO.Path;

namespace PowerSharp.Graphics.Tests.Debug;

// DisplayListSnapshot (T03.09.04, FR-DLS-093): match, mismatch, missing snapshot and update mode, each in its own temporary directory.
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DLS-093")]
public sealed class SnapshotTests
{
    // The text of OneFill(5, 5): written by hand, not by the writer under test.
    private const string FillText =
        "psdl-text 1\npage Slide 0 \"\"\nsize 100 100\nbackground none\npath1 = M 5 5 L 15 5 L 15 15 L 5 15 Z\npaint1 = Solid rgba(0 1 0 1)\nFillPath path1 paint1 NonZero\n";

    private static readonly UTF8Encoding s_utf8 = new(encoderShouldEmitUTF8Identifier: false);

    [TestMethod]
    public void Matching_Snapshot_Passes_AndWritesNothing()
    {
        using TestTempDirectory directory = new();
        string path = directory.GetPath("scene.dl.txt");
        File.WriteAllText(path, FillText, s_utf8);

        DisplayListSnapshot.AssertMatches(OneFill(5f), path, update: false);

        Assert.AreEqual(FillText, File.ReadAllText(path));
        Assert.AreEqual(1, Directory.GetFiles(directory.Path).Length, "No received file is written.");
    }

    [TestMethod]
    public void Snapshot_WithCrLfLineEndsTrailingBlanksAndByteOrderMark_StillMatches()
    {
        using TestTempDirectory directory = new();
        string path = directory.GetPath("crlf.dl.txt");
        string altered = "﻿" + FillText.Replace("\n", "  \r\n", StringComparison.Ordinal) + "\r\n\r\n";
        File.WriteAllText(path, altered, s_utf8);

        DisplayListSnapshot.AssertMatches(OneFill(5f), path, update: false);
    }

    [TestMethod]
    public void Matching_Snapshot_RemovesTheReceivedFileOfAnEarlierFailure()
    {
        using TestTempDirectory directory = new();
        string path = directory.GetPath("scene.dl.txt");
        string received = directory.GetPath("scene.received.dl.txt");
        File.WriteAllText(path, FillText, s_utf8);
        File.WriteAllText(received, "old", s_utf8);

        DisplayListSnapshot.AssertMatches(OneFill(5f), path, update: false);

        Assert.IsFalse(File.Exists(received));
    }

    [TestMethod]
    public void Mismatch_Fails_WithADiff_WritesTheReceivedFile_AndKeepsTheSnapshot()
    {
        using TestTempDirectory directory = new();
        string path = directory.GetPath("scene.dl.txt");
        File.WriteAllText(path, FillText, s_utf8);

        AssertFailedException failure = Assert.ThrowsExactly<AssertFailedException>(
            () => DisplayListSnapshot.AssertMatches(OneFill(6f), path, update: false));

        StringAssert.Contains(failure.Message, "scene.received.dl.txt");
        StringAssert.Contains(failure.Message, "POWERSHARP_UPDATE_SNAPSHOTS=1");
        StringAssert.Contains(failure.Message, "-path1 = M 5 5 L 15 5 L 15 15 L 5 15 Z\n");
        StringAssert.Contains(failure.Message, "+path1 = M 6 6 L 16 6 L 16 16 L 6 16 Z\n");
        Assert.AreEqual(FillText, File.ReadAllText(path), "The snapshot is not changed.");
        Assert.AreEqual(FillText.Replace("M 5 5 L 15 5 L 15 15 L 5 15", "M 6 6 L 16 6 L 16 16 L 6 16", StringComparison.Ordinal), File.ReadAllText(directory.GetPath("scene.received.dl.txt")));
    }

    [TestMethod]
    public void Mismatch_ShowsOnlyTheFirst40DifferingLines()
    {
        using TestTempDirectory directory = new();
        string path = directory.GetPath("long.dl.txt");
        StringBuilder bogus = new();
        for (int i = 0; i < 100; i++)
        {
            bogus.Append("line ").Append(i).Append('\n');
        }

        File.WriteAllText(path, bogus.ToString(), s_utf8);

        AssertFailedException failure = Assert.ThrowsExactly<AssertFailedException>(
            () => DisplayListSnapshot.AssertMatches(OneFill(5f), path, update: false));

        string[] lines = failure.Message.Split('\n');
        int differing = lines.Count(static line => (line.StartsWith('-') || line.StartsWith('+')) && !line.StartsWith("---", StringComparison.Ordinal) && !line.StartsWith("+++", StringComparison.Ordinal));
        Assert.AreEqual(40, differing);
        StringAssert.Contains(failure.Message, "more differing lines");
        StringAssert.Contains(failure.Message, "-line 0\n");
        Assert.IsFalse(failure.Message.Contains("-line 99\n", StringComparison.Ordinal));
    }

    [TestMethod]
    public void Missing_Snapshot_Fails_WritesTheReceivedFile_AndDoesNotCreateTheSnapshot()
    {
        using TestTempDirectory directory = new();
        string path = directory.GetPath("sub", "new.dl.txt");

        AssertFailedException failure = Assert.ThrowsExactly<AssertFailedException>(
            () => DisplayListSnapshot.AssertMatches(OneFill(5f), path, update: false));

        StringAssert.Contains(failure.Message, "does not exist");
        StringAssert.Contains(failure.Message, "new.received.dl.txt");
        StringAssert.Contains(failure.Message, "+FillPath path1 paint1 NonZero\n");
        Assert.IsFalse(File.Exists(path));
        Assert.AreEqual(FillText, File.ReadAllText(directory.GetPath("sub", "new.received.dl.txt")));
    }

    [TestMethod]
    public void UpdateMode_OverwritesAMismatchingSnapshot_AndRemovesTheReceivedFile()
    {
        using TestTempDirectory directory = new();
        string path = directory.GetPath("scene.dl.txt");
        string received = directory.GetPath("scene.received.dl.txt");
        File.WriteAllText(path, "old\n", s_utf8);
        File.WriteAllText(received, "older\n", s_utf8);

        DisplayListSnapshot.AssertMatches(OneFill(5f), path, update: true);

        Assert.AreEqual(FillText, File.ReadAllText(path));
        Assert.IsFalse(File.Exists(received));
    }

    [TestMethod]
    public void UpdateMode_CreatesAMissingSnapshot_AndItsFolder()
    {
        using TestTempDirectory directory = new();
        string path = directory.GetPath("deep", "er", "scene.dl.txt");

        DisplayListSnapshot.AssertMatches(OneFill(5f), path, update: true);

        Assert.AreEqual(FillText, File.ReadAllText(path));
        Assert.IsFalse(File.Exists(directory.GetPath("deep", "er", "scene.received.dl.txt")));
        Assert.AreEqual((byte)'p', File.ReadAllBytes(path)[0], "The file has no byte order mark.");
    }

    [TestMethod]
    public void UpdatedSnapshot_ThenMatchesWithoutUpdateMode()
    {
        using TestTempDirectory directory = new();
        string path = directory.GetPath("roundtrip.dl.txt");

        DisplayListSnapshot.AssertMatches(OneFill(7f), path, update: true);
        DisplayListSnapshot.AssertMatches(OneFill(7f), path, update: false);
    }

    [TestMethod]
    public void EnvironmentForm_WithoutTheVariable_FailsOnAMissingSnapshot()
    {
        if (Environment.GetEnvironmentVariable(SnapshotModeVariable) is not null)
        {
            Assert.Inconclusive("The update variable is set in this process.");
        }

        using TestTempDirectory directory = new();
        string path = directory.GetPath("env.dl.txt");

        _ = Assert.ThrowsExactly<AssertFailedException>(() => DisplayListSnapshot.AssertMatches(OneFill(5f), path));

        Assert.IsFalse(File.Exists(path));
        Assert.IsTrue(File.Exists(directory.GetPath("env.received.dl.txt")));
    }

    [TestMethod]
    public void ReceivedPath_ReplacesTheExtensionAndKeepsTheFolder()
    {
        Assert.AreEqual(Path.Combine("a", "b", "scene.received.dl.txt"), DisplayListSnapshot.GetReceivedPath(Path.Combine("a", "b", "scene.dl.txt")));
        Assert.AreEqual("x.y.received.dl.txt", DisplayListSnapshot.GetReceivedPath("x.y.dl.txt"));
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("scene.txt")]
    [DataRow("scene.dl.txt.bak")]
    [DataRow(".dl.txt")]
    public void InvalidSnapshotNames_AreRejected(string name)
    {
        using TestTempDirectory directory = new();

        _ = Assert.ThrowsExactly<ArgumentException>(() => DisplayListSnapshot.AssertMatches(OneFill(5f), Path.Combine(directory.Path, name), update: false));
    }

    [TestMethod]
    public void NullList_IsRejected()
    {
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => DisplayListSnapshot.AssertMatches(null!, "x.dl.txt", update: false));
    }

    private const string SnapshotModeVariable = "POWERSHARP_UPDATE_SNAPSHOTS";

    private static DisplayList OneFill(float offset)
    {
        var builder = new DisplayListBuilder(new SizeF(100f, 100f));
        var rect = new PathBuilder();
        rect.MoveTo(new Vector2(offset, offset));
        rect.LineTo(new Vector2(offset + 10f, offset));
        rect.LineTo(new Vector2(offset + 10f, offset + 10f));
        rect.LineTo(new Vector2(offset, offset + 10f));
        PathId path = builder.AddPath(rect.Close().ToPath());
        PaintId paint = builder.AddPaint(new SolidPaint(new ColorF(0f, 1f, 0f, 1f)));
        builder.FillPath(path, paint);
        return builder.Build();
    }
}

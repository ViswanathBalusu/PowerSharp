// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Graphics.Testing;
using PowerSharp.Rendering.Scene;
using PowerSharp.Testing.Snapshots;
using PowerSharp.Tests.Diagnostics;

namespace PowerSharp.Rendering.Tests.Scene.Testing;

/// <summary>
/// The snapshots of pages (TR-SCN-001): <c>Scene/Snapshots/&lt;group&gt;/&lt;case&gt;.dl.txt</c> holds the text form of the display list and, after it,
/// one line for each recorded diagnostic code. Update mode, the <c>.received</c> file and the diff are those of <see cref="DisplayListSnapshot"/>.
/// </summary>
internal static class SceneSnapshot
{
    private const string Folder = "tests/PowerSharp.Rendering.Tests/Scene/Snapshots";

    private static readonly UTF8Encoding s_utf8 = new(encoderShouldEmitUTF8Identifier: false);

    /// <summary>Compares a page with the snapshot of a case.</summary>
    /// <param name="page">The page.</param>
    /// <param name="name">The case as <c>group/case</c>.</param>
    /// <param name="codes">The diagnostic codes in the order in which they were reported.</param>
    /// <param name="withMetrics">Whether the snapshot also has the metrics of the page, a line for each element.</param>
    public static void Assert(ScenePage page, string name, IReadOnlyList<string>? codes = null, bool withMetrics = false)
    {
        AssertAt(page, RepositoryFiles.Path($"{Folder}/{name}{DisplayListSnapshot.Extension}"), codes, SnapshotMode.IsUpdateMode(), withMetrics);
    }

    /// <summary>Compares a page with the snapshot at a path.</summary>
    internal static void AssertAt(ScenePage page, string path, IReadOnlyList<string>? codes, bool update, bool withMetrics = false)
    {
        StringBuilder text = new StringBuilder(TestSceneEnvironment.Text(page)).Append('\n');
        foreach (string code in codes ?? [])
        {
            _ = text.Append("diagnostic ").Append(code).Append('\n');
        }

        if (withMetrics)
        {
            _ = text.Append("metrics\n").Append(MetricsSerializer.ToText(page.Metrics));
        }

        string received = Snapshot.Normalize(text.ToString());
        string receivedPath = DisplayListSnapshot.GetReceivedPath(path);
        bool exists = File.Exists(path);
        string expected = exists ? Snapshot.Normalize(File.ReadAllText(path, s_utf8)) : string.Empty;
        if (exists && expected == received)
        {
            File.Delete(receivedPath);
            return;
        }

        _ = Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        if (update)
        {
            File.WriteAllText(path, received, s_utf8);
            File.Delete(receivedPath);
            return;
        }

        File.WriteAllText(receivedPath, received, s_utf8);
        string diff = UnifiedDiff.Create(expected, received, exists ? path : "(missing snapshot)", receivedPath);
        string what = exists ? $"The page differs from the snapshot '{path}'." : $"The snapshot '{path}' does not exist.";
        Microsoft.VisualStudio.TestTools.UnitTesting.Assert.Fail(
            $"{what} The received text was written to '{receivedPath}'. If it is right, run the tests once with "
            + $"{SnapshotMode.UpdateEnvironmentVariable}=1 and review the change like code.\n{diff}");
    }
}

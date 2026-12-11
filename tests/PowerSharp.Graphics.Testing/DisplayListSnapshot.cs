// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Text;
using PowerSharp.Graphics.Debug;
using PowerSharp.Testing.Snapshots;

namespace PowerSharp.Graphics.Testing;

/// <summary>
/// Snapshot assertions for display lists (FR-DLS-093): the canonical text of a list (<see cref="DisplayListTextWriter"/>) is compared with a
/// committed <c>.dl.txt</c> file.
/// </summary>
/// <remarks>
/// <para>
/// <b>Comparison.</b> Both texts are normalized with <see cref="Snapshot.Normalize"/> first (LF line ends, no byte order mark, no trailing white
/// space, one final line end), so a snapshot that a checkout or an editor gave other line ends still matches.
/// </para>
/// <para>
/// <b>Failure.</b> A snapshot that is missing or differs fails the test and leaves the received text next to it, in
/// <c>&lt;name&gt;.received.dl.txt</c> for <c>&lt;name&gt;.dl.txt</c>, so it can be reviewed with any diff tool and moved over the snapshot. The
/// failure message holds a unified diff (<see cref="UnifiedDiff"/>) cut after the first <see cref="MaxDifferingLines"/> differing lines. A
/// received file from an earlier failure is deleted when the snapshot matches or is updated.
/// </para>
/// <para>
/// <b>Update mode.</b> Snapshots are written, and a missing one created, only when the environment variable
/// <see cref="SnapshotMode.UpdateEnvironmentVariable"/> (<c>POWERSHARP_UPDATE_SNAPSHOTS</c>) is <c>1</c>; the call then passes. Like every
/// snapshot assertion, it fails in a continuous-integration run when that variable is set (FR-TST-302). Review the changed files like code.
/// </para>
/// </remarks>
public static class DisplayListSnapshot
{
    /// <summary>The extension that a snapshot file name must end with.</summary>
    public const string Extension = ".dl.txt";

    /// <summary>The number of differing lines (lines that start with <c>-</c> or <c>+</c>) of the diff that a failure message shows.</summary>
    public const int MaxDifferingLines = 40;

    private const string ReceivedSuffix = ".received";

    private static readonly UTF8Encoding s_utf8 = new(encoderShouldEmitUTF8Identifier: false);

    /// <summary>Fails the test unless the text of a display list equals the committed snapshot, or writes the snapshot in update mode.</summary>
    /// <param name="list">The display list.</param>
    /// <param name="snapshotPath">The path of the snapshot file; its name must end with <c>.dl.txt</c>. The file need not exist.</param>
    /// <exception cref="ArgumentNullException"><paramref name="list"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="snapshotPath"/> is empty or its file name does not end with <c>.dl.txt</c>.</exception>
    /// <exception cref="NotSupportedException">The list uses a construct that has no text form yet (<see cref="DisplayListTextWriter"/>).</exception>
    /// <exception cref="AssertFailedException">The snapshot is missing or differs and update mode is off, or update mode is requested in a CI run.</exception>
    public static void AssertMatches(DisplayList list, string snapshotPath)
    {
        ArgumentNullException.ThrowIfNull(list);
        ArgumentException.ThrowIfNullOrEmpty(snapshotPath);
        AssertMatches(list, snapshotPath, SnapshotMode.IsUpdateMode());
    }

    /// <summary>The form of <see cref="AssertMatches(DisplayList, string)"/> with an explicit mode, for tests of the helper itself, which must not depend on the environment.</summary>
    /// <param name="list">The display list.</param>
    /// <param name="snapshotPath">The path of the snapshot file; its name must end with <c>.dl.txt</c>.</param>
    /// <param name="update"><see langword="true"/> to write the snapshot when it is missing or differs instead of failing.</param>
    /// <exception cref="ArgumentNullException"><paramref name="list"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="snapshotPath"/> is empty or its file name does not end with <c>.dl.txt</c>.</exception>
    /// <exception cref="NotSupportedException">The list uses a construct that has no text form yet.</exception>
    /// <exception cref="AssertFailedException">The snapshot is missing or differs and <paramref name="update"/> is <see langword="false"/>.</exception>
    public static void AssertMatches(DisplayList list, string snapshotPath, bool update)
    {
        ArgumentNullException.ThrowIfNull(list);
        string receivedPath = GetReceivedPath(snapshotPath);
        string received = Snapshot.Normalize(DisplayListTextWriter.ToText(list));

        bool exists = File.Exists(snapshotPath);
        string expected = exists ? Snapshot.Normalize(File.ReadAllText(snapshotPath, s_utf8)) : string.Empty;
        if (exists && string.Equals(expected, received, StringComparison.Ordinal))
        {
            DeleteIfExists(receivedPath);
            return;
        }

        if (update)
        {
            Write(snapshotPath, received);
            DeleteIfExists(receivedPath);
            return;
        }

        Write(receivedPath, received);
        string diff = Limit(UnifiedDiff.Create(expected, received, exists ? snapshotPath : "(missing snapshot)", receivedPath));
        string what = exists
            ? $"The display list differs from the snapshot '{snapshotPath}'."
            : $"The snapshot '{snapshotPath}' does not exist.";
        Assert.Fail(
            $"{what} The received text was written to '{receivedPath}'. If it is right, move it over the snapshot or run the tests once with "
            + $"{SnapshotMode.UpdateEnvironmentVariable}=1, and review the change like code.\n{diff}");
    }

    /// <summary>Gets the path of the file that receives the text of a failing comparison.</summary>
    /// <param name="snapshotPath">The path of the snapshot file; its name must end with <c>.dl.txt</c>.</param>
    /// <returns>The path of <c>&lt;name&gt;.received.dl.txt</c> in the folder of the snapshot.</returns>
    /// <exception cref="ArgumentException"><paramref name="snapshotPath"/> is empty or its file name does not end with <c>.dl.txt</c>.</exception>
    public static string GetReceivedPath(string snapshotPath)
    {
        ArgumentException.ThrowIfNullOrEmpty(snapshotPath);
        if (!snapshotPath.EndsWith(Extension, StringComparison.Ordinal) || snapshotPath.Length == Extension.Length
            || snapshotPath[snapshotPath.Length - Extension.Length - 1] is '/' or '\\')
        {
            throw new ArgumentException($"The snapshot path '{snapshotPath}' must name a file that ends with '{Extension}'.", nameof(snapshotPath));
        }

        return string.Concat(snapshotPath.AsSpan(0, snapshotPath.Length - Extension.Length), ReceivedSuffix, Extension);
    }

    private static void Write(string path, string text)
    {
        string? directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        File.WriteAllText(path, text, s_utf8);
    }

    private static void DeleteIfExists(string path)
    {
        if (File.Exists(path))
        {
            File.Delete(path);
        }
    }

    // Keeps the two header lines and everything up to the MaxDifferingLines-th line that starts with '-' or '+' (headers excluded).
    private static string Limit(string diff)
    {
        int position = 0;
        int differing = 0;
        int line = 0;
        while (position < diff.Length)
        {
            int lf = diff.IndexOf('\n', position);
            int end = lf < 0 ? diff.Length : lf + 1;
            if (line >= 2 && (diff[position] == '-' || diff[position] == '+'))
            {
                differing++;
                if (differing > MaxDifferingLines)
                {
                    return string.Concat(diff.AsSpan(0, position), "... (more differing lines; see the received file)\n");
                }
            }

            position = end;
            line++;
        }

        return diff;
    }
}

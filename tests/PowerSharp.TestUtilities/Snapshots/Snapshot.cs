// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Xml;

namespace PowerSharp.Testing.Snapshots;

/// <summary>
/// Golden-file ("snapshot") assertions (FR-TST-300). <see cref="Match"/> compares the output of the code under test
/// with a golden file in the <c>Snapshots</c> folder beside the calling test file and fails with a unified diff.
/// </summary>
/// <remarks>
/// <para>
/// The golden file of a test is <c>Snapshots/&lt;test file&gt;.&lt;test method&gt;[.&lt;name&gt;]&lt;extension&gt;</c>, for example
/// <c>Snapshots/WidgetTests.Render_Default_ShowsTitle.txt</c> for <c>WidgetTests.cs</c>. Both the output and the golden
/// file are normalized before they are compared (<see cref="Normalize(string)"/>, then by the extension: canonical JSON
/// or canonical XML), so line ends and trailing white space in the file never matter. A missing golden file is a failure, not a pass. The golden files are written only when the
/// environment variable <see cref="UpdateEnvironmentVariable"/> is <c>1</c> (FR-TST-302); the file then holds the
/// normalized output and the test passes. In a CI run (<see cref="SnapshotMode"/>) the variable makes every call fail at once.
/// </para>
/// <para>
/// The folder is derived from <see cref="CallerFilePathAttribute"/>. In a build with deterministic source paths
/// (CI) the compiler records <c>/_/tests/...</c> instead of the real path; the folder is then found below the
/// directory that holds <c>PowerSharp.slnx</c>, searched upwards from the test assembly.
/// </para>
/// </remarks>
public static class Snapshot
{
    /// <summary>The environment variable that makes <see cref="Match"/> write golden files instead of failing.</summary>
    public const string UpdateEnvironmentVariable = SnapshotMode.UpdateEnvironmentVariable;

    /// <summary>The name of the folder that holds the golden files, beside the test file.</summary>
    public const string FolderName = "Snapshots";

    private const string RepositoryMarker = "PowerSharp.slnx";
    private const int MaxDiffLinesInMessage = 400;

    /// <summary>The result of comparing an output with its golden file.</summary>
    internal enum Outcome
    {
        /// <summary>The normalized output equals the golden file.</summary>
        Matched,

        /// <summary>Update mode created a missing golden file.</summary>
        Created,

        /// <summary>Update mode rewrote a golden file that differed.</summary>
        Updated,
    }

    /// <summary>Compares <paramref name="actual"/> with the golden file of the calling test.</summary>
    /// <param name="actual">The output of the code under test.</param>
    /// <param name="name">A suffix for a test that checks more than one output, or <see langword="null"/>.</param>
    /// <param name="extension">The extension of the golden file, with the dot; it only helps editors, for example <c>.json</c>.</param>
    /// <param name="callerFilePath">Filled in by the compiler: the file of the test.</param>
    /// <param name="callerMemberName">Filled in by the compiler: the test method.</param>
    /// <exception cref="AssertFailedException">The golden file is missing or differs (and update mode is off).</exception>
    public static void Match(
        string actual,
        string? name = null,
        string extension = ".txt",
        [CallerFilePath] string callerFilePath = "",
        [CallerMemberName] string callerMemberName = "")
    {
        ArgumentNullException.ThrowIfNull(actual);
        string path = GetGoldenPath(callerFilePath, callerMemberName, name, extension);
        MatchAt(actual, path, Environment.GetEnvironmentVariable);
    }

    /// <summary>Gets the path of the golden file of a test.</summary>
    /// <param name="callerFilePath">The file of the test.</param>
    /// <param name="callerMemberName">The test method.</param>
    /// <param name="name">The suffix for a second output of the same test, or <see langword="null"/>.</param>
    /// <param name="extension">The extension with the dot.</param>
    /// <returns>The absolute path of the golden file; the file need not exist.</returns>
    public static string GetGoldenPath(string callerFilePath, string callerMemberName, string? name = null, string extension = ".txt")
    {
        return GetGoldenPath(callerFilePath, callerMemberName, name, extension, AppContext.BaseDirectory);
    }

    /// <summary>Normalizes text for comparison (FR-TST-301): LF line ends, no byte order mark, no trailing white space on a line, one final line end.</summary>
    /// <param name="text">The text of an output or of a golden file.</param>
    /// <returns>
    /// The normalized text: the empty string for an empty text, otherwise the lines separated by LF and ended by exactly
    /// one LF; blank lines at the end are dropped. Trailing spaces and tabs are removed from every line, which agrees
    /// with <c>trim_trailing_whitespace</c> of the repository <c>.editorconfig</c> that editors apply to golden files.
    /// </returns>
    public static string Normalize(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (text.Length > 0 && text[0] == '﻿')
        {
            text = text.Substring(1);
        }

        string[] lines = text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Split('\n');
        int count = lines.Length;
        while (count > 0 && lines[count - 1].AsSpan().TrimEnd(" \t").Length == 0)
        {
            count--;
        }

        StringBuilder result = new(text.Length + 1);
        for (int i = 0; i < count; i++)
        {
            result.Append(lines[i].AsSpan().TrimEnd(" \t")).Append('\n');
        }

        return result.ToString();
    }

    /// <summary>Normalizes an output or a golden file by the extension of the golden file (FR-TST-301): <c>.json</c> to RFC 8785, <c>.xml</c> and <c>.rels</c> to the canonical XML of the semantic diff, and all of them as text.</summary>
    private static string Normalize(string text, string extension, string what)
    {
        string plain = Normalize(text);
        try
        {
            return extension switch
            {
                ".json" => Normalize(JsonCanonicalizer.Canonicalize(plain)),
                ".xml" or ".rels" => Normalize(CanonicalXmlWriter.Write(text.TrimStart('\uFEFF'))),
                _ => plain,
            };
        }
        catch (Exception ex) when (ex is JsonException or XmlException)
        {
            Assert.Fail("The " + what + " is not valid " + extension + ": " + ex.Message);
            return plain;
        }
    }

    // Canonical JSON is one line, which a line diff cannot show well.
    private static string Readable(string normalized, string extension)
    {
        return extension == ".json" ? Normalize(JsonCanonicalizer.Indent(normalized)) : normalized;
    }

    /// <summary>Gets a value indicating whether the value of <see cref="UpdateEnvironmentVariable"/> asks for an update.</summary>
    /// <param name="value">The value of the variable, or <see langword="null"/> when it is not set.</param>
    /// <returns><see langword="true"/> only for <c>1</c>.</returns>
    internal static bool IsUpdateRequested(string? value)
    {
        return SnapshotMode.IsUpdateRequested(value);
    }

    /// <summary>The testable body of <see cref="Match"/>: the golden path and the environment are parameters. The CI guard of <see cref="SnapshotMode"/> runs first, so a forbidden update request fails even when the output matches.</summary>
    internal static void MatchAt(string actual, string goldenPath, Func<string, string?> getVariable)
    {
        bool update = SnapshotMode.Resolve(getVariable);
        _ = Verify(actual, goldenPath, update);
    }

    /// <summary>The testable core of <see cref="MatchAt"/>: the golden path and the mode are parameters.</summary>
    internal static Outcome Verify(string actual, string goldenPath, bool update)
    {
        string extension = Path.GetExtension(goldenPath);
        string normalized = Normalize(actual, extension, "output");
        if (!File.Exists(goldenPath))
        {
            if (update)
            {
                Write(goldenPath, normalized);
                return Outcome.Created;
            }

            Assert.Fail(
                $"The snapshot '{goldenPath}' does not exist. Review the output below; if it is right, create the file by running the tests once with {UpdateEnvironmentVariable}=1."
                + "\n" + Limit(UnifiedDiff.Create(string.Empty, normalized, "(missing golden file)", goldenPath)));
        }

        string golden = Normalize(File.ReadAllText(goldenPath, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false)));
        try
        {
            golden = Normalize(golden, extension, "snapshot '" + goldenPath + "'");
        }
        catch (AssertFailedException) when (update)
        {
            // A golden file that cannot be read is replaced.
        }

        if (string.Equals(golden, normalized, StringComparison.Ordinal))
        {
            return Outcome.Matched;
        }

        if (update)
        {
            Write(goldenPath, normalized);
            return Outcome.Updated;
        }

        Assert.Fail(
            $"The output differs from the snapshot '{goldenPath}'. If the change is intended, update the file by running the tests once with {UpdateEnvironmentVariable}=1 and review the change like code."
            + "\n" + Limit(UnifiedDiff.Create(Readable(golden, extension), Readable(normalized, extension), goldenPath, "actual")));
        return Outcome.Matched;
    }

    /// <summary>The testable core of <see cref="GetGoldenPath(string, string, string?, string)"/>: the search start for deterministic paths is a parameter.</summary>
    internal static string GetGoldenPath(string callerFilePath, string callerMemberName, string? name, string extension, string searchStart)
    {
        ArgumentException.ThrowIfNullOrEmpty(callerFilePath);
        ArgumentException.ThrowIfNullOrEmpty(callerMemberName);
        ArgumentNullException.ThrowIfNull(extension);
        if (extension.Length < 2 || extension[0] != '.')
        {
            throw new ArgumentException($"The extension '{extension}' must start with a dot and have at least one more character.", nameof(extension));
        }

        string directory = Path.GetDirectoryName(MapDeterministicPath(callerFilePath, searchStart))
            ?? throw new ArgumentException($"The path '{callerFilePath}' has no directory.", nameof(callerFilePath));
        string file = Path.GetFileNameWithoutExtension(callerFilePath) + "." + callerMemberName;
        if (!string.IsNullOrEmpty(name))
        {
            file += "." + name;
        }

        // A backslash is a separator on Windows and an ordinary character elsewhere; a snapshot has to have one name on every system.
        if (file.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || file.Contains('\\') || name?.Contains("..", StringComparison.Ordinal) == true)
        {
            throw new ArgumentException($"'{file}' cannot be the name of a snapshot file; use letters, digits, '_', '-' and '.' in the snapshot name.", nameof(name));
        }

        return Path.Combine(directory, FolderName, file + extension);
    }

    // With DeterministicSourcePaths the compiler writes /_/<path below the repository> for the file of the caller.
    private static string MapDeterministicPath(string callerFilePath, string searchStart)
    {
        bool mapped = callerFilePath.StartsWith("/_/", StringComparison.Ordinal) || callerFilePath.StartsWith("\\_\\", StringComparison.Ordinal);
        if (!mapped)
        {
            return callerFilePath;
        }

        string? current = searchStart;
        while (!string.IsNullOrEmpty(current))
        {
            if (File.Exists(Path.Combine(current, RepositoryMarker)))
            {
                string relative = callerFilePath.Substring(3).Replace('\\', '/');
                return Path.Combine(current, relative.Replace('/', Path.DirectorySeparatorChar));
            }

            current = Path.GetDirectoryName(current);
        }

        throw new InvalidOperationException(
            $"The test file path '{callerFilePath}' was rewritten by deterministic source paths and the repository root ('{RepositoryMarker}') was not found above '{searchStart}'.");
    }

    private static void Write(string path, string normalized)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, normalized, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
    }

    private static string Limit(string diff)
    {
        int position = 0;
        for (int line = 0; line < MaxDiffLinesInMessage; line++)
        {
            int lf = diff.IndexOf('\n', position);
            if (lf < 0)
            {
                return diff;
            }

            position = lf + 1;
        }

        return position >= diff.Length ? diff : string.Concat(diff.AsSpan(0, position), "... (diff truncated)\n");
    }
}

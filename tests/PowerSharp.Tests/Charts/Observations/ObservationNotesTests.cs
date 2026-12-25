// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Enumeration;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using PowerSharp.Tests.Equations;

namespace PowerSharp.Tests.Charts.Observations;

/// <summary>TR-CHM-007: every observed statement has a fixture and a result, and every fixture serves a statement (T16.16.01).</summary>
[TestClass]
public sealed partial class ObservationNotesTests
{
    [TestMethod]
    [TestCategory("TR-CHM-007")]
    public void Every_statement_of_the_notes_has_fixtures_and_a_result()
    {
        string[] fixtures = ReadFixtures();
        List<(string Id, string[] Fixtures, string Result)> notes = ReadNotes();

        Assert.IsGreaterThan(40, notes.Count);
        Assert.AreEqual(notes.Count, notes.Select(static row => row.Id).Distinct().Count());
        foreach ((string id, string[] patterns, string result) in notes)
        {
            Assert.IsNotEmpty(patterns, id);
            Assert.IsGreaterThan(10, result.Length, id);
            foreach (string pattern in patterns)
            {
                Assert.IsTrue(fixtures.Any(name => FileSystemName.MatchesSimpleExpression(pattern, name, ignoreCase: false)), id + ": " + pattern);
            }
        }
    }

    [TestMethod]
    [TestCategory("TR-CHM-007")]
    public void Every_fixture_of_the_manifest_serves_a_statement()
    {
        string[] patterns = [.. ReadNotes().SelectMany(static row => row.Fixtures)];

        string[] unused = [.. ReadFixtures().Where(name => !patterns.Any(pattern => FileSystemName.MatchesSimpleExpression(pattern, name, ignoreCase: false)))];

        Assert.IsEmpty(unused, string.Join(", ", unused));
    }

    [TestMethod]
    [TestCategory("TR-CHM-007")]
    public void The_manifest_has_the_statements_of_the_notes_and_the_build()
    {
        using JsonDocument manifest = ReadManifest();
        JsonElement root = manifest.RootElement;
        string notes = File.ReadAllText(NotesPath);

        StringAssert.Contains(notes, root.GetProperty("build").GetString());
        StringAssert.Contains(root.GetProperty("build").GetString()!, "build 20625");
        CollectionAssert.AreEqual(
            ReadNotes().Select(static row => row.Id + "|" + row.Result).ToArray(),
            root.GetProperty("statements").EnumerateArray().Select(static item => item.GetProperty("id").GetString() + "|" + item.GetProperty("result").GetString()).ToArray());
        Assert.IsTrue(File.Exists(Path.Combine(Folder, root.GetProperty("script").GetString()!)));
    }

    private static string Folder => Path.Combine(EquationTestData.RepositoryRoot(), "corpus", "charts", "observations");

    private static string NotesPath => Path.Combine(EquationTestData.RepositoryRoot(), "docs", "notes", "chart-observations.md");

    private static JsonDocument ReadManifest()
    {
        return JsonDocument.Parse(File.ReadAllText(Path.Combine(Folder, "manifest.json")));
    }

    private static string[] ReadFixtures()
    {
        using JsonDocument manifest = ReadManifest();
        return [.. manifest.RootElement.GetProperty("fixtures").EnumerateArray().Select(static item => item.GetProperty("id").GetString()!)];
    }

    // The rows of the statement tables start with the name of the statement in code marks.
    private static List<(string Id, string[] Fixtures, string Result)> ReadNotes()
    {
        List<(string, string[], string)> rows = [];
        foreach (string line in File.ReadAllLines(NotesPath))
        {
            if (Row().Match(line) is { Success: true } row)
            {
                rows.Add((row.Groups[1].Value, [.. Code().Matches(row.Groups[2].Value).Select(static match => match.Groups[1].Value)], row.Groups[3].Value));
            }
        }

        return rows;
    }

    [GeneratedRegex(@"^\| `([a-z0-9-]+)` \| ([^|]*) \| (.*) \| [^|]* \|$")]
    private static partial Regex Row();

    [GeneratedRegex("`([^`]+)`")]
    private static partial Regex Code();
}

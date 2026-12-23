// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using PowerSharp.Tests.Diagnostics;

namespace PowerSharp.Rendering.Tests.Docs;

/// <summary>The checks of a guide below <c>docs/guides</c> or another folder: its C# code is the code of its test, and its relative links lead to files.</summary>
internal static partial class GuideDocument
{
    private const string Guides = "docs/guides";

    /// <summary>Checks that every line of the C# blocks of a guide is a line of the test file that compiles and runs them.</summary>
    public static void AssertCompiled(string guide, string testFile, string folder = Guides)
    {
        var compiled = File.ReadAllLines(RepositoryFiles.Path("tests/PowerSharp.Rendering.Tests/Docs/" + testFile)).Select(static line => line.Trim()).ToHashSet(StringComparer.Ordinal);
        string[] blocks = [.. CodeBlock().Matches(Text(guide, folder)).Select(static match => match.Groups[1].Value)];

        Assert.AreNotEqual(0, blocks.Length);
        foreach (string line in blocks.SelectMany(static block => block.Split('\n')).Select(static line => line.Trim()))
        {
            Assert.IsTrue(line.Length == 0 || compiled.Contains(line), "The guide has a line that the test does not compile: " + line);
        }
    }

    /// <summary>Checks that the relative links and pictures of a guide are files.</summary>
    public static void AssertLinks(string guide, string folder = Guides)
    {
        foreach (string target in Link().Matches(Text(guide, folder)).Select(static match => match.Groups[1].Value).Where(static target => !target.Contains("://", StringComparison.Ordinal)))
        {
            string path = Path.GetFullPath(Path.Combine(RepositoryFiles.Path(folder), target.Split('#')[0]));
            Assert.IsTrue(File.Exists(path) || Directory.Exists(path), target);
        }
    }

    private static string Text(string guide, string folder)
    {
        return File.ReadAllText(RepositoryFiles.Path(folder + "/" + guide));
    }

    [GeneratedRegex("```csharp\r?\n(.*?)```", RegexOptions.Singleline)]
    private static partial Regex CodeBlock();

    [GeneratedRegex(@"\]\(([^)#][^)]*)\)")]
    private static partial Regex Link();
}

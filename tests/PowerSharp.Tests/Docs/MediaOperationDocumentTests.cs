// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Linq;
using PowerSharp.AgentInterface.Operations;
using System.Text.RegularExpressions;
using PowerSharp.Tests.Diagnostics;

namespace PowerSharp.Tests.Docs;

/// <summary>Each operation of <c>docs/agents/operations/media-and-objects.md</c> (T15.23.04) has an example that is a request of its schema.</summary>
[TestClass]
public sealed partial class MediaOperationDocumentTests
{
    [TestMethod]
    public void EverySectionOfAnOperation_HasAnExampleOfThatOperation()
    {
        string page = File.ReadAllText(RepositoryFiles.Path("docs/agents/operations/media-and-objects.md"));
        string[] sections = [.. Section().Matches(page).Select(static match => match.Groups[1].Value)];

        Assert.HasCount(23, sections);
        foreach (string name in sections)
        {
            Match example = Regex.Match(page, "## " + name + "\r?\n[\\s\\S]*?```json\r?\n(.*?)\r?\n```", RegexOptions.None, TimeSpan.FromSeconds(1));
            Assert.IsTrue(example.Success, name);
            // Refs of the page are placeholders; any text is a ref to the reader of requests.
            RequestReadResult result = RequestReader.Read("{\"ops\":[" + example.Groups[1].Value + "]}", OperationRegistry.Core);
            Assert.IsEmpty(result.Errors, name + ": " + string.Join(' ', result.Errors.Select(static error => error.ToString())));
            Assert.AreEqual(name, result.Request!.Operations[0].Op);
        }
    }

    [GeneratedRegex("^## ((?:add|set|remove|replace|generate|delete)\\w+)\r?$", RegexOptions.Multiline)]
    private static partial Regex Section();
}

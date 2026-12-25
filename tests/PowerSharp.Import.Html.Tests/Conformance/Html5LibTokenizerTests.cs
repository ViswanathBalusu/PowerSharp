// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using PowerSharp.Testing;
using PowerSharp.Testing.Suites;

namespace PowerSharp.Import.Html.Tests.Conformance;

/// <summary>
/// Runs the tokenizer tests of html5lib-tests (T31.24.08, TR-IMP-011) when the suite is in the cache, and a file of our own in the same format always. At least 98 % of the
/// cases in implemented states have to pass, and the others have to be those of the list <c>knownFailures</c> of the suite in <c>tests/external-suites.json</c>.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-IMP-011")]
[Requirement("FR-IMP-342")]
public sealed class Html5LibTokenizerTests
{
    private const string Suite = "html5lib-tests";
    private const double RequiredShare = 0.98;

    /// <summary>Tests of our own in the format of the suite; the expected tokens and errors were worked out by hand from WHATWG HTML 13.2.5.</summary>
    private const string OwnTests = """
        {"tests": [
        {"description": "Tag with attributes", "input": "<A B=1 a='2' c>x</a >", "output": [["StartTag", "a", {"a": "2", "b": "1", "c": ""}], ["Character", "x"], ["EndTag", "a"]]},
        {"description": "Self-closing", "input": "<br/>", "output": [["StartTag", "br", {}, true]]},
        {"description": "Characters count as one token", "input": "a&amp;b&#x41;", "output": [["Character", "a&"], ["Character", "bA"]]},
        {"description": "Comment", "input": "<!--a-b-->", "output": [["Comment", "a-b"]]},
        {"description": "Bogus comment", "input": "</ a>", "output": [["Comment", " a"]], "errors": [{"code": "invalid-first-character-of-tag-name", "line": 1, "col": 3}]},
        {"description": "DOCTYPE", "input": "<!DOCTYPE html><!doctype>", "output": [["DOCTYPE", "html", null, null, true], ["DOCTYPE", null, null, null, false]],
          "errors": [{"code": "missing-doctype-name", "line": 1, "col": 25}]},
        {"description": "End tag in two states", "input": "<b></title>", "initialStates": ["RCDATA state", "RAWTEXT state"], "lastStartTag": "xmp", "output": [["Character", "<b></title>"]]},
        {"description": "End tag of the element", "input": "a</xmp>", "initialStates": ["RCDATA state", "RAWTEXT state", "Script data state"], "lastStartTag": "xmp", "output": [["Character", "a"], ["EndTag", "xmp"]]},
        {"description": "PLAINTEXT", "input": "</plaintext>", "initialStates": ["PLAINTEXT state"], "output": [["Character", "</plaintext>"]]},
        {"description": "CDATA section", "input": "a]]>", "initialStates": ["CDATA section state"], "output": [["Character", "a"]]},
        {"description": "NUL, escaped twice", "input": "\\u0000<a\\u0000>", "doubleEscaped": true, "output": [["Character", "\\u0000"], ["StartTag", "a\\uFFFD", {}]],
          "errors": [{"code": "unexpected-null-character", "line": 1, "col": 1}, {"code": "unexpected-null-character", "line": 1, "col": 4}]}
        ]}
        """;

    [TestMethod]
    public void OwnTests_AllPass()
    {
        IReadOnlyList<Html5LibTokenizerTest> tests = Html5LibTokenizerSuite.Read("own.test", System.Text.Encoding.UTF8.GetBytes(OwnTests), out int skipped);

        Html5LibTokenizerReport report = Html5LibTokenizerSuite.Run(tests, skipped);

        Assert.AreEqual(1, report.Skipped);
        Assert.AreEqual(13, report.Cases);
        Assert.IsEmpty(report.Failures, string.Join("\n", report.Failures));
    }

    // A wrong expectation is found and told, of the tokens and of the errors.
    [TestMethod]
    public void Failure_NamesTheCaseAndTheDifference()
    {
        const string Wrong = """{"tests": [{"description": "x", "input": "<a>", "output": [["EndTag", "a"]]}, {"description": "y", "input": "</>", "output": []}]}""";

        Html5LibTokenizerReport report = Html5LibTokenizerSuite.Run(Html5LibTokenizerSuite.Read("w.test", System.Text.Encoding.UTF8.GetBytes(Wrong), out _), 0);

        Assert.AreEqual("x: expected </a>, got <a>", report.Failures["w.test#1 Data state"]);
        Assert.AreEqual("y: expected the errors [], got [missing-end-tag-name]", report.Failures["w.test#2 Data state"]);
    }

    [TestMethod]
    [TestCategory(TestCategories.External)]
    [Timeout(TestTimeouts.Slow)]
    public void Suite_PassesButForTheKnownDeviations()
    {
        var suites = ExternalSuites.Open(ExternalSuites.FindRepositoryRoot(AppContext.BaseDirectory));
        if (!suites.AreCached(Suite))
        {
            Assert.Inconclusive($"The suite {Suite} is not in the cache; fetch it with: {ExternalSuites.FetchCommand} -- --only {Suite}");
        }

        List<Html5LibTokenizerTest> tests = [];
        int skipped = 0;
        using (var archive = new ZipArchive(new MemoryStream(suites.Read(Suite)[0])))
        {
            foreach (ZipArchiveEntry entry in archive.Entries.Where(static entry => entry.FullName.Contains("/tokenizer/", StringComparison.Ordinal) && entry.Name.EndsWith(".test", StringComparison.Ordinal))
                .OrderBy(static entry => entry.Name, StringComparer.Ordinal))
            {
                using Stream stream = entry.Open();
                var content = new MemoryStream();
                stream.CopyTo(content);
                tests.AddRange(Html5LibTokenizerSuite.Read(entry.Name, content.ToArray(), out int others));
                skipped += others;
            }
        }

        Html5LibTokenizerReport report = Html5LibTokenizerSuite.Run(tests, skipped);
        string details = string.Join("\n", report.Failures.Select(static failure => failure.Key + ": " + failure.Value));

        Assert.IsGreaterThan(1000, report.Cases, "The archive has too few tests of the tokenizer.");
        CollectionAssert.AreEquivalent(suites.Get(Suite).KnownFailures.ToArray(), report.Failures.Keys.ToArray(), details);
        Assert.IsGreaterThanOrEqualTo(RequiredShare, 1 - ((double)report.Failures.Count / report.Cases), details);
    }
}

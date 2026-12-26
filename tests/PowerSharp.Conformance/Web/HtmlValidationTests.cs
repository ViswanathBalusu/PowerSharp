// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Export.Web.Tests.Visual;
using PowerSharp.Testing;

namespace PowerSharp.Conformance.Web;

/// <summary>
/// The pages of the corpus against the rules of HTML (T30.27.01). <see cref="HtmlConformance"/> checks them everywhere; the Nu Html Checker, which TR-WEB-003 names, checks them where it is installed.
/// </summary>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("TR-WEB-003")]
public sealed class HtmlValidationTests
{
    public required TestContext TestContext { get; set; }

    [TestMethod]
    [DynamicData(nameof(WebCorpus.Exports), typeof(WebCorpus))]
    [Timeout(900_000, CooperativeCancellation = true)]
    public void ExportsOfTheCorpus_AreValid(string export)
    {
        var errors = new SortedDictionary<string, string>(StringComparer.Ordinal);
        int pages = 0;
        foreach ((string id, Presentation deck) in WebCorpus.Load(TestContext.CancellationToken))
        {
            foreach ((string name, string page) in WebCorpus.PagesOf(WebCorpus.Export(deck, export)))
            {
                pages++;
                foreach (string error in HtmlConformance.Check(page))
                {
                    // The first place of each kind: what is in quotes and the numbers differ from page to page.
                    _ = errors.TryAdd(Kind(error), id + " " + name + ": " + error);
                }
            }
        }

        TestContext.WriteLine(FormattableString.Invariant($"{pages} pages."));
        Assert.IsGreaterThan(0, pages);
        Assert.IsEmpty(errors, string.Join('\n', errors.Values.Take(40)));
    }

    [TestMethod]
    [TestCategory(TestCategories.External)]
    [DynamicData(nameof(WebCorpus.Exports), typeof(WebCorpus))]
    [Timeout(1_800_000, CooperativeCancellation = true)]
    public void ExportsOfTheCorpus_PassTheNuHtmlChecker(string export)
    {
        if (NuHtmlChecker.Command is not { } command)
        {
            Assert.Inconclusive("The Nu Html Checker is not installed. Set " + NuHtmlChecker.Variable + " to its command vnu, or put it on PATH.");
            return;
        }

        using var folder = new TestTempDirectory();
        int count = 0;
        foreach ((string id, Presentation deck) in WebCorpus.Load(TestContext.CancellationToken))
        {
            foreach ((string name, string page) in WebCorpus.PagesOf(WebCorpus.Export(deck, export)))
            {
                string file = FormattableString.Invariant($"{++count:D5}-{id}-{name}");
                File.WriteAllText(Path.Combine(folder.Path, string.Concat(file.Select(static c => char.IsAsciiLetterOrDigit(c) || c is '-' or '.' ? c : '_'))), page, new UTF8Encoding(false));
            }
        }

        string errors = NuHtmlChecker.Check(command, folder.Path);
        Assert.AreEqual(string.Empty, errors.Length > 4000 ? errors[..4000] : errors);
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    public void TheDeckWithEverything_IsValid()
    {
        using Presentation deck = AccessibleDeck.Create();
        foreach (string export in WebCorpus.Exports.Select(static row => (string)row[0]))
        {
            foreach ((string name, string page) in WebCorpus.PagesOf(WebCorpus.Export(deck, export)))
            {
                Assert.IsEmpty(HtmlConformance.Check(page), export + " " + name + "\n" + string.Join('\n', HtmlConformance.Check(page)));
            }
        }
    }

    // The checker must find what is wrong, and nothing in a page that is right.
    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [DataRow("<p>A &amp; B&#160;&#x2014; <a href=\"#x\" id=\"x\">c</a><br></p><ul><li><p>d</p></li></ul>", null)]
    [DataRow("<table><thead><tr><th scope=\"col\" colspan=\"2\">a</th></tr></thead><tbody><tr><td>b</td><td>c</td></tr></tbody></table>", null)]
    [DataRow("<svg viewBox=\"0 0 1 1\" role=\"img\" aria-label=\"x\"><defs><clipPath id=\"c\"/></defs><path d=\"M0 0\" clip-path=\"url(#c)\"/></svg>", null)]
    [DataRow("<p><b>a</p>", "</p> ends <b>")]
    [DataRow("<div>a", "</body> ends <div>")]
    [DataRow("a </b>", "ends nothing")]
    [DataRow("<p>a & b</p>", "An & is not a reference")]
    [DataRow("<p>a < b</p>", "is not written as a reference")]
    [DataRow("<p id=a>a</p>", "without quotes")]
    [DataRow("<p id=\"a\" id=\"b\">a</p>", "twice")]
    [DataRow("<p id=\"a\">a</p><p id=\"a\">b</p>", "is there twice")]
    [DataRow("<blink>a</blink>", "is not an element of HTML")]
    [DataRow("<p align=\"left\">a</p>", "which it cannot have")]
    [DataRow("<p><div>a</div></p>", "holds only phrases")]
    [DataRow("<span><h2>a</h2></span>", "holds only phrases")]
    [DataRow("<ul><p>a</p></ul>", "stands in <ul>")]
    [DataRow("<div><li>a</li></div>", "stands in <div>")]
    [DataRow("<table><tr><td>a</td><td rowspan=\"2\">b</td></tr></table>", "spans more rows")]
    [DataRow("<table><tr><td rowspan=\"2\">a</td><td>b</td></tr><tr><td>c</td></tr></table><table><tr>x<td>a</td></tr></table>", "has a text beside")]
    [DataRow("<a href=\"#a\" id=\"a\"><button type=\"button\">a</button></a>", "can be used and stands in")]
    [DataRow("<img src=\"a.png\">", "has no alt")]
    [DataRow("<img src=\"a b.png\" alt=\"\">", "has the address")]
    [DataRow("<img src=\"a.png\" alt=\"\" width=\"9.5\">", "not a number of pixels")]
    [DataRow("<a href=\"#none\">a</a>", "which is not there")]
    [DataRow("<p aria-labelledby=\"none\" role=\"note\">a</p>", "which is not there")]
    [DataRow("<svg><path d=\"M0 0\" fill=\"url(#none)\"/></svg>", "paints with")]
    [DataRow("<svg><script>1</script></svg>", "does not belong in a picture")]
    [DataRow("<div role=\"picture\">a</div>", "which there is not")]
    [DataRow("<div aria-name=\"x\">a</div>", "which there is not")]
    [DataRow("<div aria-hidden=\"yes\">a</div>", "has the value")]
    [DataRow("<div aria-label=\"x\">a</div>", "no role that can have one")]
    [DataRow("<div aria-hidden=\"true\"><a href=\"https://example.com/\">a</a></div>", "can have the focus")]
    [DataRow("<style>p{}</style>", "stands in <body>")]
    [DataRow("<svg aria-hidden=\"true\" display=\"none\"><style>p{}</style></svg>", null)]
    [DataRow("<main>a</main><main>b</main>", "more than one main")]
    [DataRow("<p lang=\"\">a</p>", "has the language")]
    public void TheChecker_FindsWhatIsWrong(string body, string? expected)
    {
        List<string> errors = HtmlConformance.Check("<!DOCTYPE html>\n<html lang=\"en\"><head><meta charset=\"utf-8\"><title>x</title></head><body>" + body + "</body></html>");

        if (expected is null)
        {
            Assert.IsEmpty(errors, string.Join('\n', errors));
        }
        else
        {
            Assert.IsTrue(errors.Any(error => error.Contains(expected, StringComparison.Ordinal)), string.Join('\n', errors));
        }
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [DataRow("<html lang=\"en\"><head><meta charset=\"utf-8\"><title>x</title></head><body></body></html>", "does not start with")]
    [DataRow("<!DOCTYPE html><html><head><meta charset=\"utf-8\"><title>x</title></head><body></body></html>", "has no language")]
    [DataRow("<!DOCTYPE html><html lang=\"en\"><head><meta charset=\"utf-8\"><title> </title></head><body></body></html>", "one title")]
    [DataRow("<!DOCTYPE html><html lang=\"en\"><head><title>x</title></head><body></body></html>", "character set")]
    [DataRow("<!DOCTYPE html><html lang=\"en\"><body></body></html>", "one html element")]
    public void TheChecker_FindsAWrongHead(string page, string expected)
    {
        List<string> errors = HtmlConformance.Check(page);

        Assert.IsTrue(errors.Any(error => error.Contains(expected, StringComparison.Ordinal)), string.Join('\n', errors));
    }

    private static string Kind(string error)
    {
        return string.Concat(error.Split('"').Where(static (_, i) => i % 2 == 0)).Where(static c => !char.IsAsciiDigit(c)).Aggregate(new StringBuilder(), static (text, c) => text.Length < 90 ? text.Append(c) : text).ToString();
    }
}

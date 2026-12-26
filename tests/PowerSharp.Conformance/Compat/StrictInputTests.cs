// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Conformance.Pptx;
using PowerSharp.Formats.Pptx;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;
using PowerSharp.Testing.Corpus;
using CorpusApi = PowerSharp.Testing.Corpus.Corpus;

namespace PowerSharp.Conformance.Compat;

/// <summary>
/// Strict input (T35.15.06, NFR-NFR-246): the Strict form of a corpus deck loads into the same model, compared as the full
/// <see cref="DeckView"/>, as its Transitional form.
/// </summary>
/// <remarks>
/// Both forms of each corpus deck are saved by PowerSharp from one loaded model. The Strict files that PowerPoint itself writes are
/// compared with their Transitional twins by <c>ConformanceReadTests</c>, which is what tells an error that reader and writer share.
/// </remarks>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("NFR-NFR-246")]
public sealed partial class StrictInputTests
{
    // The clock stands still: the view shows the current time in date fields, and both forms must show the same.
    private static readonly LoadOptions s_load = new() { Format = DocumentFormat.Pptx, TimeProvider = new TestClock() };

    [TestMethod]
    public void Load_TheStrictMinimalDeck_GivesTheModelOfTheTransitionalOne()
    {
        Assert.AreEqual(
            Describe(MinimalPptx.Transitional(), OoxmlConformance.Transitional, "minimal"),
            Describe(MinimalPptx.Strict(), OoxmlConformance.Strict, "minimal"));
    }

    [TestMethod]
    [Timeout(600_000, CooperativeCancellation = true)]
    public void Load_TheStrictFormOfEveryCorpusDeck_GivesTheModelOfItsTransitionalForm()
    {
        CorpusFile[] decks = [.. CorpusApi.Query("format:pptx and not malformed and not hostile and not encrypted").Where(static file => file.IsCached)];
        if (decks.Length == 0)
        {
            Assert.Inconclusive("The corpus cache holds no PPTX deck. Fill it with: " + CorpusApi.FetchCommand);
        }

        var failures = new List<string>();
        foreach (CorpusFile deck in decks)
        {
            try
            {
                (byte[] transitional, byte[] strict) = BothForms(deck.ReadAllBytes());
                string expected = Describe(transitional, OoxmlConformance.Transitional, deck.Id);
                string actual = Describe(strict, OoxmlConformance.Strict, deck.Id);
                if (!string.Equals(expected, actual, StringComparison.Ordinal))
                {
                    failures.Add(deck.Id + ": " + FirstDifference(expected, actual));
                }
            }
            catch (Exception exception) when (exception is PowerSharpException or AssertFailedException)
            {
                failures.Add(deck.Id + ": " + exception.Message);
            }
        }

        Assert.AreEqual(0, failures.Count, string.Join('\n', failures));
    }

    private static (byte[] Transitional, byte[] Strict) BothForms(byte[] package)
    {
        using var presentation = Presentation.Load(new MemoryStream(package, writable: false), s_load);
        return (Save(presentation, OoxmlConformance.Transitional), Save(presentation, OoxmlConformance.Strict));

        static byte[] Save(Presentation presentation, OoxmlConformance conformance)
        {
            using var output = new MemoryStream();
            presentation.Save(output, DocumentFormat.Pptx, new SaveOptions { Pptx = new PptxSaveOptions { Conformance = conformance } });
            return output.ToArray();
        }
    }

    // The sizes of kept content count the namespace names, which differ in length between the editions.
    private static void RemoveKeptSizes(JsonNode? node)
    {
        if (node is JsonObject item)
        {
            foreach (string name in (string[])["preserved", "preservedParts"])
            {
                foreach (JsonNode? kept in item[name] as JsonArray ?? [])
                {
                    _ = (kept as JsonObject)?.Remove("bytes"); // The kept children of a chart are plain names.
                }
            }

            foreach (KeyValuePair<string, JsonNode?> member in item)
            {
                RemoveKeptSizes(member.Value);
            }
        }
        else if (node is JsonArray array)
        {
            foreach (JsonNode? member in array)
            {
                RemoveKeptSizes(member);
            }
        }
    }

    // The Strict types of these transforms (ST_PositiveFixedPercentage, ST_FixedPercentage) hold two decimals at most, the Transitional ones three.
    private static string RoundFixedPercentages(string view)
    {
        return FixedPercentage().Replace(view, static match =>
            match.Groups["name"].Value + "(" + Math.Round(decimal.Parse(match.Groups["value"].Value, CultureInfo.InvariantCulture), 2, MidpointRounding.AwayFromZero).ToString("0.##", CultureInfo.InvariantCulture) + "%)");
    }

    [GeneratedRegex(@"\b(?<name>tint|shade|alpha|alphaOff)\((?<value>-?\d+\.\d{3})%\)", RegexOptions.CultureInvariant)]
    private static partial Regex FixedPercentage();

    // The version and the entity tag identify the loaded document, not its content.
    private static string Describe(byte[] package, OoxmlConformance conformance, string deck)
    {
        using var presentation = Presentation.Load(new MemoryStream(package, writable: false), s_load);
        Assert.AreEqual(conformance, presentation.SourceConformance, deck);
        JsonObject view = JsonNode.Parse(presentation.Describe(new DescribeOptions { Detail = DetailLevel.Full }).ToJson())!.AsObject();
        _ = view.Remove("version");
        _ = view.Remove("etag");
        ConformanceClassMembers.CheckAndRemove(view, conformance, deck);
        RemoveKeptSizes(view);
        string text = view.ToJsonString();
        return conformance == OoxmlConformance.Transitional ? RoundFixedPercentages(text) : text;
    }

    private static string FirstDifference(string expected, string actual)
    {
        int at = 0;
        while (at < expected.Length && at < actual.Length && expected[at] == actual[at])
        {
            at++;
        }

        return "transitional ..." + Around(expected, at) + "... strict ..." + Around(actual, at) + "...";

        static string Around(string text, int at)
        {
            int start = Math.Max(0, at - 80);
            return text[start..Math.Min(text.Length, at + 80)];
        }
    }
}

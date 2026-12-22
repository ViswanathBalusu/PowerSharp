// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Xml.Linq;
using PowerSharp.Equations;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using CorpusApi = PowerSharp.Testing.Corpus.Corpus;
using CorpusFile = PowerSharp.Testing.Corpus.CorpusFile;

namespace PowerSharp.Tests.Formats.Pptx.Omml;

/// <summary>
/// The decks with equations that PowerPoint saved (T19.04.01, T19.03.04): every <c>a14:m</c> is in the model, a save after an edit elsewhere on the slide writes it as it was read, and an equation written from
/// the model says the same as the one of PowerPoint.
/// </summary>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("SR-MTH-004")]
[Requirement("SR-MTH-008")]
[Requirement("FR-MTH-015")]
public sealed class MathCorpusTests
{
    private static readonly XNamespace s_a14 = "http://schemas.microsoft.com/office/drawing/2010/main";
    private static readonly XNamespace s_a = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private static readonly XNamespace s_m = "http://schemas.openxmlformats.org/officeDocument/2006/math";

    [TestMethod]
    [DataRow("math-structures-1", 116)]
    [DataRow("math-structures-2", 59)]
    [DataRow("math-structures-3", 51)]
    public void TheEquationsOfPowerPoint_AreInTheModel_AndSurviveASave(string name, int count)
    {
        byte[] package = Deck(name);
        Dictionary<string, string[]> expected = Equations(package, static math => math.ToString(System.Xml.Linq.SaveOptions.DisableFormatting));
        Assert.AreEqual(count, expected.Values.Sum(static equations => equations.Length));

        using Presentation deck = MathDeck.Load(package, out _);
        MathItem[] items = Items(deck);
        Assert.HasCount(count, items);
        Assert.IsTrue(items.All(static item => item.Xml is not null));
        foreach (Slide slide in deck.Slides)
        {
            slide.Name = "changed";
        }

        Dictionary<string, string[]> written = Equations(MathDeck.Save(deck), static math => math.ToString(System.Xml.Linq.SaveOptions.DisableFormatting));

        foreach ((string part, string[] equations) in expected)
        {
            Assert.HasCount(equations.Length, written[part]);
            for (int i = 0; i < equations.Length; i++)
            {
                Assert.AreEqual(equations[i], written[part][i], part);
            }
        }
    }

    [TestMethod]
    [DataRow("math-structures-1")]
    [DataRow("math-structures-2")]
    [DataRow("math-structures-3")]
    public void AnEquationWrittenFromTheModel_SaysTheSameAsThatOfPowerPoint(string name)
    {
        byte[] package = Deck(name);
        Dictionary<string, string[]> expected = Equations(package, Meaning);

        using Presentation deck = MathDeck.Load(package, out _);
        foreach (MathItem item in Items(deck))
        {
            item.MarkContentEdited();
        }

        foreach (Slide slide in deck.Slides)
        {
            slide.Name = "changed";
        }

        Dictionary<string, string[]> written = Equations(MathDeck.Save(deck), Meaning);

        foreach ((string part, string[] equations) in expected)
        {
            Assert.HasCount(equations.Length, written[part]);
            for (int i = 0; i < equations.Length; i++)
            {
                Assert.AreEqual(equations[i], written[part][i], part);
            }
        }
    }

    private static MathItem[] Items(Presentation deck)
    {
        return [.. deck.Slides.SelectMany(static slide => slide.Shapes.Descendants()).OfType<AutoShape>().Select(static shape => shape.TextBody).OfType<TextBody>()
            .SelectMany(static body => body.Paragraphs).SelectMany(static paragraph => paragraph.Items).OfType<MathItem>()];
    }

    private static Dictionary<string, string[]> Equations(byte[] package, Func<XElement, string> text)
    {
        using var zip = new ZipArchive(new MemoryStream(package, writable: false));
        return zip.Entries.Where(static entry => entry.FullName.StartsWith("ppt/slides/slide", StringComparison.Ordinal)).ToDictionary(
            static entry => entry.FullName,
            entry =>
            {
                using Stream stream = entry.Open();
                var part = XDocument.Load(stream, System.Xml.Linq.LoadOptions.PreserveWhitespace);
                return part.Descendants(s_a14 + "m").Select(text).ToArray();
            },
            StringComparer.Ordinal);
    }

    // The equation without what says nothing: the places of declarations, the order of attributes, property elements without content, and the spelling of flags (SR-MTH-009).
    private static string Meaning(XElement math)
    {
        var copy = new XElement(math);
        copy.DescendantsAndSelf().Attributes().Where(static attribute => attribute.IsNamespaceDeclaration).Remove();
        // PowerPoint 16.0 writes m:strikeTLBR in front of m:strikeBLTR; the schema has them the other way round.
        foreach (XElement strike in copy.Descendants(s_m + "strikeTLBR").Where(static element => element.ElementsAfterSelf(s_m + "strikeBLTR").Any()).ToArray())
        {
            XElement last = strike.ElementsAfterSelf(s_m + "strikeBLTR").First();
            strike.Remove();
            last.AddAfterSelf(strike);
        }

        bool isChanged = true;
        while (isChanged)
        {
            XElement[] empty = [.. copy.Descendants().Where(static element => !element.HasElements && !element.HasAttributes && (element.Name == s_a + "rPr" || (element.Name.Namespace == s_m && element.Name.LocalName.EndsWith("Pr", StringComparison.Ordinal))))];
            isChanged = empty.Length > 0;
            empty.Remove();
        }

        foreach (XElement element in copy.DescendantsAndSelf())
        {
            if ((element.Name == s_m + "aln" || element.Name == s_m + "nor") && !element.HasAttributes)
            {
                element.SetAttributeValue(s_m + "val", "1");
            }

            if (element.Attribute(s_m + "val") is { Value: "on" or "off" } flag)
            {
                flag.Value = flag.Value == "on" ? "1" : "0";
            }

            element.ReplaceAttributes(element.Attributes().OrderBy(static attribute => attribute.Name.ToString(), StringComparer.Ordinal).ToArray());
        }

        return copy.ToString(System.Xml.Linq.SaveOptions.DisableFormatting);
    }

    private static byte[] Deck(string name)
    {
        CorpusFile? file = CorpusApi.Query("format:pptx and not malformed").FirstOrDefault(candidate => candidate.Id == "team-authored/" + name);
        if (file is null || !file.IsCached)
        {
            Assert.Inconclusive("The deck team-authored/" + name + " is not in corpus/.cache. Fill it with: " + CorpusApi.FetchCommand);
        }

        return file.ReadAllBytes();
    }
}

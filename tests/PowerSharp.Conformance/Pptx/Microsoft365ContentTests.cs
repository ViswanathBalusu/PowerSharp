// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Xml.Linq;
using PowerSharp.Conformance.RoundTrip;
using PowerSharp.Formats.Pptx;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;
using PowerSharp.Tests.Formats.Pptx.Repairs;
using CorpusApi = PowerSharp.Testing.Corpus.Corpus;

namespace PowerSharp.Conformance.Pptx;

/// <summary>
/// Content that only Microsoft 365 writes, read and written without a difference (T21.16.06; TR-PPTX-011, FR-PPTX-109). Each file of <c>tests/PowerSharp.Conformance/Pptx/Microsoft365</c> holds the markup of one feature, and the
/// test puts it into <see cref="RepairDeck"/>.
/// </summary>
/// <remarks>
/// <para>
/// <b>The files.</b> <c>insert</c> holds markup for a place of the deck: <c>shapes</c> (the end of the shape tree of slide 1), <c>pageExtensions</c> (the end of its <c>p:cSld</c>), <c>slide</c> (the end of
/// <c>p:sld</c>) and <c>slideId</c> (the entry of slide 1 in the presentation). <c>part</c> is a further part with its content or its <c>base64</c> data, and the relationship that leads to it; without
/// <c>source</c> it is a relationship of the package.
/// </para>
/// <para>
/// <b>What they are not.</b> The markup is written by hand from the published schemas that <c>spec</c> names; PowerPoint did not make it and has not opened it. The extension URIs of the cameo placeholder and
/// of the live feed are not published, so those in <c>cameo.xml</c> are stand-ins, and Loop components are missing because no public document describes them.
/// </para>
/// </remarks>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("TR-PPTX-011")]
[Requirement("FR-PPTX-109")]
public sealed class Microsoft365ContentTests
{
    private const string FirstSlideId = "id=\"256\" r:id=\"rId5\"";

    /// <summary>The names of the fixtures.</summary>
    public static IEnumerable<string> Fixtures()
    {
        return Directory.EnumerateFiles(Folder(), "*.xml").Select(static path => Path.GetFileNameWithoutExtension(path)).Order(StringComparer.Ordinal);
    }

    [TestMethod]
    [DynamicData(nameof(Fixtures))]
    [Timeout(60_000, CooperativeCancellation = true)]
    public void SaveWithoutEdits_KeepsTheContent(string fixture)
    {
        AssertRoundTrip(fixture, new SaveOptions(), static _ => { });
    }

    [TestMethod]
    [DynamicData(nameof(Fixtures))]
    [Timeout(60_000, CooperativeCancellation = true)]
    public void SaveWithForceRewrite_KeepsTheContent(string fixture)
    {
        AssertRoundTrip(fixture, new SaveOptions { Pptx = new PptxSaveOptions { ForceRewrite = true } }, static _ => { });
    }

    [TestMethod]
    [DynamicData(nameof(Fixtures))]
    [Timeout(60_000, CooperativeCancellation = true)]
    public void SaveAfterAnEditElsewhere_KeepsTheContent(string fixture)
    {
        // The edit goes back before the save: the parts are written from the model, and the result must still be what was read.
        AssertRoundTrip(fixture, new SaveOptions(), static presentation =>
        {
            Slide slide = presentation.Slides[0];
            string? name = slide.Name;
            slide.Name = "edited";
            slide.Name = name;
        });
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    public void Fixtures_CoverTheFeaturesOfTheRequirement()
    {
        string[] expected =
        [
            "add-ins-and-revisions", "cameo", "creation-ids", "decorative-shapes", "designer", "model-3d", "modern-comments", "narration-and-recording", "sensitivity-labels",
        ];

        Assert.AreEqual(string.Join(' ', expected), string.Join(' ', Fixtures()));
    }

    private static void AssertRoundTrip(string fixture, SaveOptions options, Action<Presentation> edit)
    {
        byte[] input = Deck(fixture);
        IRoundTripSubject subject = RoundTripSubject.Create(
            "pptx",
            stream =>
            {
                var presentation = Presentation.Load(stream, new LoadOptions { Format = DocumentFormat.Pptx });
                Assert.IsEmpty(presentation.LoadReport.Repairs, fixture);
                edit(presentation);
                return presentation;
            },
            (presentation, output) => presentation.Save(output, DocumentFormat.Pptx, options));

        RoundTripFileResult result = new RoundTripHarness(subject, PptxNormalizations.Profile).RunFile(fixture, input);

        Assert.AreEqual(RoundTripOutcome.Passed, result.Outcome, string.Join(Environment.NewLine, result.Failures));
    }

    private static byte[] Deck(string fixture)
    {
        XElement root = XDocument.Load(Path.Combine(Folder(), fixture + ".xml")).Root!;
        var deck = new RepairDeck();
        foreach (XElement insert in root.Elements("insert"))
        {
            string markup = string.Concat(insert.Elements().Select(static e => e.ToString(System.Xml.Linq.SaveOptions.DisableFormatting)));
            (string part, string before) = insert.Attribute("at")!.Value switch
            {
                "shapes" => (RepairDeck.Slide1, "</p:spTree>"),
                "pageExtensions" => (RepairDeck.Slide1, "</p:cSld>"),
                "slide" => (RepairDeck.Slide1, "</p:sld>"),
                "slideId" => (RepairDeck.Main, "/>"),
                string other => throw new InvalidOperationException(other),
            };
            string text = TextOf(part);
            int at = part == RepairDeck.Main ? text.IndexOf(FirstSlideId, StringComparison.Ordinal) + FirstSlideId.Length : text.LastIndexOf(before, StringComparison.Ordinal);
            Assert.IsGreaterThan(0, at, fixture);
            text = part == RepairDeck.Main ? text[..at] + ">" + markup + "</p:sldId>" + text[(at + before.Length)..] : text[..at] + markup + text[at..];
            deck.With(part, text);
        }

        OpcBuilder builder = deck.Build();
        RemoveOldComments(builder);

        // PowerPoint links the first theme to the presentation part as well, and so does a save of the library.
        builder.Parts.Single(static p => p.PartName == RepairDeck.Main).AddRelationship(RepairDeck.R + "/theme", "theme/theme1.xml", id: "rIdT");
        foreach (XElement part in root.Elements("part"))
        {
            string name = part.Attribute("name")!.Value;
            string id = part.Attribute("id")!.Value;
            string relationship = part.Attribute("relationship")!.Value;
            if (part.Attribute("source") is { } source)
            {
                builder.Parts.Single(p => p.PartName == source.Value).AddRelationship(relationship, name, id: id);
            }
            else
            {
                builder.AddPackageRelationship(relationship, name[1..], id: id);
            }

            string contentType = part.Attribute("contentType")!.Value;
            if (part.Attribute("base64") is { } data)
            {
                builder.AddPart(name, contentType, Convert.FromBase64String(data.Value));
            }
            else
            {
                builder.AddPart(name, contentType, part.Elements().Single().ToString(System.Xml.Linq.SaveOptions.DisableFormatting));
            }
        }

        return builder.Build();

        string TextOf(string part)
        {
            return deck.Build().Parts.Single(p => p.PartName == part).Xml!;
        }
    }

    // A deck has comments of one kind only: the old ones of the base deck would stand beside the modern ones.
    private static void RemoveOldComments(OpcBuilder builder)
    {
        builder.Parts.Remove(builder.Parts.Single(static p => p.PartName == RepairDeck.Comments1));
        IList<OpcRelationship> relationships = builder.Parts.Single(static p => p.PartName == RepairDeck.Slide1).Relationships;
        relationships.Remove(relationships.Single(static r => r.Type.EndsWith("/comments", StringComparison.Ordinal)));
    }

    private static string Folder()
    {
        return Path.Combine(CorpusApi.Default.RepositoryRoot, "tests", "PowerSharp.Conformance", "Pptx", "Microsoft365");
    }
}

// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Xml.Linq;
using PowerSharp.Formatting;
using PowerSharp.Media;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Resources;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Tables;
using PowerSharp.Testing;
using PowerSharp.Testing.Conformance;
using PowerSharp.Testing.Corpus;
using CorpusApi = PowerSharp.Testing.Corpus.Corpus;

namespace PowerSharp.Conformance.Resources;

/// <summary>
/// Saves decks with linked pictures and media under <see cref="LinkedResourceSavePolicy.EmbedResolved"/> (T05.11.03, FR-DIA-243). The decks with linked media are those of the corpus. The
/// only linked picture of the corpus is a linked SVG picture, which no member of the model holds, so the decks with linked raster pictures are saved here first.
/// </summary>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("FR-DIA-243")]
public sealed class EmbedLinkedResourcesTests
{
    private const string PackageRelationships = "http://schemas.openxmlformats.org/package/2006/relationships";

    private static readonly byte[] s_png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==");
    private static readonly byte[] s_mp4 = [0, 0, 0, 0x14, .. "ftypisom"u8, 0, 0, 2, 0, .. "isom"u8, 0, 0, 0, 8, .. "mdat"u8];
    private static readonly byte[] s_wav = [.. "RIFF"u8, 38, 0, 0, 0, .. "WAVEfmt "u8, 16, 0, 0, 0, 1, 0, 1, 0, 0x40, 0x1F, 0, 0, 0x40, 0x1F, 0, 0, 1, 0, 8, 0, .. "data"u8, 2, 0, 0, 0, 0x80, 0x80];

    [TestMethod]
    [DataRow("team-authored/ppt-media-converted", 4)]
    [DataRow("team-authored/powersharp-media-resaved", 2)]
    [Timeout(60_000, CooperativeCancellation = true)]
    public void CorpusDeck_WithLinkedMedia_HoldsTheContentInstead(string id, int links)
    {
        using var deck = Presentation.Load(Read(id), new LoadOptions { Format = DocumentFormat.Pptx });
        ExternalResourceInfo[] linked = [.. Links(deck)];
        Assert.HasCount(links, linked);

        byte[] saved = Save(deck, new Resolver());

        AssertEmbedded(saved, linked);
        using var loaded = Presentation.Load(saved);
        MediaFrame[] frames = [.. loaded.Slides.SelectMany(static slide => slide.Shapes.Descendants()).OfType<MediaFrame>()];
        Assert.IsGreaterThanOrEqualTo(links, frames.Count(static frame => frame.Source is EmbeddedMedia media && (media.Asset.Length == s_mp4.Length || media.Asset.Length == s_wav.Length)));
        Assert.IsFalse(frames.Any(static frame => frame.Source is LinkedMedia or MissingMedia));
    }

    [TestMethod]
    [Timeout(60_000, CooperativeCancellation = true)]
    public void DeckWithLinkedPictures_HoldsTheContentInstead()
    {
        byte[] input = DeckWithPictures();
        using var deck = Presentation.Load(input);
        ExternalResourceInfo[] linked = [.. Links(deck)];
        Assert.HasCount(4, linked);
        var resolver = new Resolver();

        byte[] saved = Save(deck, resolver);

        AssertEmbedded(saved, linked);
        Assert.AreEqual(2, resolver.Requests.Count, "A target that several elements share is resolved once.");
        Assert.AreEqual(1, Entries(saved).Count(static entry => entry.StartsWith("ppt/media/", StringComparison.Ordinal)), "The same bytes are stored once.");
    }

    [TestMethod]
    [Timeout(60_000, CooperativeCancellation = true)]
    public void Links_ThatAreNotResolvedOrAreNoPicture_StayLinks()
    {
        byte[] input = DeckWithPictures();
        foreach (Resolver resolver in (Resolver[])[new Resolver { Refuses = static _ => true }, new Resolver { Picture = "no picture"u8.ToArray() }])
        {
            using var deck = Presentation.Load(input);
            string[] before = [.. Links(deck).Select(static link => link.ToString())];

            byte[] saved = Save(deck, resolver);

            SchemaAssert.Valid(saved);
            using var loaded = Presentation.Load(saved);
            CollectionAssert.AreEqual(before, Links(loaded).Select(static link => link.ToString()).ToArray());
        }
    }

    [TestMethod]
    [Timeout(60_000, CooperativeCancellation = true)]
    public void LinkedSvgPicture_StaysALink_AndIsAKnownGap()
    {
        using var deck = Presentation.Load(Read("team-authored/svg-picture-link"), new LoadOptions { Format = DocumentFormat.Pptx });
        var resolver = new Resolver();

        byte[] saved = Save(deck, resolver);

        SchemaAssert.Valid(saved);
        Assert.IsEmpty(resolver.Requests);
        Assert.AreEqual(ExternalResourceGaps.UnrecordedExternalRelationships, deck.ExternalResourceGaps & ExternalResourceGaps.UnrecordedExternalRelationships);
        CollectionAssert.Contains(ExternalTargets(saved), "https://example.com/mark.svg");
    }

    // A picture, a shape with a picture fill, a background and a table cell; the first two link to one file.
    private static byte[] DeckWithPictures()
    {
        using var deck = Presentation.Create();
        Slide slide = deck.Slides.Add(deck.Masters[0].Layouts[0]);
        static Rect2D Box(int left)
        {
            return new Rect2D(Length.FromInches(left), Length.FromInches(1), Length.FromInches(1), Length.FromInches(1));
        }

        static PictureFill Linked(string target)
        {
            return new PictureFill(new Blip { Link = new Uri(target, UriKind.RelativeOrAbsolute) });
        }

        PictureFrame picture = slide.Shapes.Shapes.AddPicture(deck.Images.Add(s_png).Reference, Box(1));
        picture.Fill = Linked("https://example.com/a.png");
        AutoShape rectangle = slide.Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, Box(3));
        rectangle.Format.Fill = Linked("https://example.com/a.png");
        slide.Background.SetFill(Linked("https://example.com/b.png"));
        Table table = slide.Shapes.Shapes.AddTable(1, 1, Box(5));
        table[0, 0].Format.Fill = Linked("https://example.com/b.png");
        using var output = new MemoryStream();
        deck.Save(output, DocumentFormat.Pptx);
        return output.ToArray();
    }

    private static byte[] Read(string id)
    {
        CorpusFile file = CorpusApi.Default.Get(id);
        if (!file.IsCached)
        {
            Assert.Inconclusive(id + " is not in the cache; run: " + CorpusApi.FetchCommand);
        }

        return file.ReadAllBytes();
    }

    private static byte[] Save(Presentation deck, Resolver resolver)
    {
        using var output = new MemoryStream();
        deck.Save(output, DocumentFormat.Pptx, new SaveOptions { LinkedResources = LinkedResourceSavePolicy.EmbedResolved, Resources = new ResourceResolutionOptions { Resolver = resolver } });
        return output.ToArray();
    }

    // The links that the policy speaks of: pictures and media that the model holds.
    private static IEnumerable<ExternalResourceInfo> Links(Presentation deck)
    {
        return deck.GetExternalResources().Where(static item => item.SourcePartName is null && item.Kind is ResourceKind.Image or ResourceKind.Audio or ResourceKind.Video);
    }

    private static void AssertEmbedded(byte[] saved, ExternalResourceInfo[] linked)
    {
        SchemaAssert.Valid(saved);
        string[] targets = ExternalTargets(saved);
        foreach (ExternalResourceInfo item in linked)
        {
            CollectionAssert.DoesNotContain(targets, item.Target);
        }

        using var loaded = Presentation.Load(saved);
        Assert.IsEmpty(loaded.LoadReport.Repairs, "The output loads without a repair.");
        Assert.IsEmpty(Links(loaded).ToArray());
    }

    private static string[] ExternalTargets(byte[] package)
    {
        using var zip = new ZipArchive(new MemoryStream(package, writable: false), ZipArchiveMode.Read);
        var targets = new List<string>();
        foreach (ZipArchiveEntry entry in zip.Entries.Where(static entry => entry.FullName.EndsWith(".rels", StringComparison.Ordinal)))
        {
            using Stream stream = entry.Open();
            targets.AddRange(XDocument.Load(stream).Descendants(XName.Get("Relationship", PackageRelationships))
                .Where(static relationship => (string?)relationship.Attribute("TargetMode") == "External")
                .Select(static relationship => (string)relationship.Attribute("Target")!));
        }

        return [.. targets];
    }

    private static string[] Entries(byte[] package)
    {
        using var zip = new ZipArchive(new MemoryStream(package, writable: false), ZipArchiveMode.Read);
        return [.. zip.Entries.Select(static entry => entry.FullName)];
    }

    // Answers with a small file of the kind that is asked for, whatever the address says.
    private sealed class Resolver : IResourceResolver
    {
        internal List<ResourceRequest> Requests { get; } = [];

        internal Func<ResourceRequest, bool> Refuses { get; init; } = static _ => false;

        internal byte[] Picture { get; init; } = s_png;

        public ValueTask<ResourceResolution> ResolveAsync(ResourceRequest request, CancellationToken cancellationToken)
        {
            Requests.Add(request);
            return ValueTask.FromResult<ResourceResolution>(
                Refuses(request) ? new ResourceResolution.NotFound()
                : new ResourceResolution.Provided(request.Kind switch
                {
                    ResourceKind.Video => ResourceContent.FromBytes(s_mp4, "video/mp4"),
                    ResourceKind.Audio => ResourceContent.FromBytes(s_wav, "audio/wav"),
                    _ => ResourceContent.FromBytes(Picture, "image/png"),
                }));
        }
    }
}

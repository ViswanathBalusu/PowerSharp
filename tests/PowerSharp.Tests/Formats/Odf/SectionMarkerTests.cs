// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats;
using PowerSharp.Formats.Conversion;
using PowerSharp.Formats.Odf;
using PowerSharp.Formats.Odf.Writer;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Odf;

/// <summary>Tests of <see cref="SectionMarkerWriter"/> and <see cref="SectionMarkerReader"/> through a save and a load (T23.19.01, FR-ODP-410).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ODP-410")]
public sealed class SectionMarkerTests
{
    private static readonly SaveOptions s_markers = new() { Odp = new OdpSaveOptions { Extensions = OdfExtensions.PowerSharpRoundTrip } };

    private static Presentation Deck(int slides)
    {
        var presentation = Presentation.Create();
        for (int i = 0; i < slides; i++)
        {
            _ = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
        }

        return presentation;
    }

    private static Presentation RoundTrip(Presentation presentation, DocumentFormat format, SaveOptions save, LoadOptions? load = null)
    {
        var stream = new MemoryStream();
        presentation.Save(stream, format, save);
        stream.Position = 0;
        return Presentation.Load(stream, load);
    }

    private static string Describe(Presentation presentation)
    {
        return string.Join(", ", presentation.Sections.Select(static section => section.Name + " " + section.Slides.Count));
    }

    [TestMethod]
    [DataRow(DocumentFormat.Odp)]
    [DataRow(DocumentFormat.Fodp)]
    public void Sections_WithMarkers_ComeBack(DocumentFormat format)
    {
        using Presentation presentation = Deck(5);
        _ = presentation.Sections.Add("One <&>", presentation.Slides[0]);
        _ = presentation.Sections.Add("Two", presentation.Slides[1]);
        _ = presentation.Sections.Add("Three", presentation.Slides[4]);
        var collector = new ConversionReportCollector();

        using Presentation loaded = RoundTrip(presentation, format, s_markers with { Odp = s_markers.Odp with { ReportCollector = collector } });

        Assert.AreEqual("One <&> 1, Two 3, Three 1", Describe(loaded));
        CollectionAssert.AreEqual(presentation.Sections.Select(static section => section.Id).ToArray(), loaded.Sections.Select(static section => section.Id).ToArray());
        Assert.IsFalse(collector.Report!.Losses.Any(static loss => loss.Code == "PS2352"));
    }

    [TestMethod]
    public void Sections_WithoutSlides_KeepTheirPlaces()
    {
        using Presentation presentation = Deck(2);
        _ = presentation.Sections.Add("One", presentation.Slides[0]);
        _ = presentation.Sections.Add("Two", presentation.Slides[1]);
        _ = presentation.Sections.AddEmpty("Between", 1);
        _ = presentation.Sections.AddEmpty("Last", 3);

        using Presentation loaded = RoundTrip(presentation, DocumentFormat.Odp, s_markers);

        Assert.AreEqual("One 1, Between 0, Two 1, Last 0", Describe(loaded));
    }

    [TestMethod]
    public void Sections_WithoutMarkers_AreReported()
    {
        using Presentation presentation = Deck(2);
        _ = presentation.Sections.Add("One", presentation.Slides[0]);
        var collector = new ConversionReportCollector();

        using Presentation loaded = RoundTrip(presentation, DocumentFormat.Odp, new SaveOptions { Odp = new OdpSaveOptions { Extensions = OdfExtensions.None, ReportCollector = collector } });

        Assert.HasCount(0, loaded.Sections);
        Assert.IsTrue(collector.Report!.Losses.Any(static loss => loss.Code == "PS2352"));
    }

    [TestMethod]
    public void Sections_LoadedWithoutMarkers_AreNotMade()
    {
        using Presentation presentation = Deck(2);
        _ = presentation.Sections.Add("One", presentation.Slides[0]);

        using Presentation loaded = RoundTrip(presentation, DocumentFormat.Odp, s_markers, new LoadOptions { Odp = new OdpLoadOptions { UseRoundTripMarkers = false } });

        Assert.HasCount(0, loaded.Sections);
    }
}

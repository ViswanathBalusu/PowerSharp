// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Localization;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Conformance.Localization;

/// <summary>
/// The time-zone matrix (T35.14.03, NFR-NFR-232, TR-NFR-005): with a fixed <see cref="TimeProvider"/>, the outputs of the same work are the
/// same while the time zone of the process is UTC, America/Los_Angeles, Asia/Kolkata and Pacific/Chatham.
/// </summary>
/// <remarks>
/// The zone of the process is set in the cache of <see cref="TimeZoneInfo"/>, the one way that works on every operating system (Windows
/// ignores <c>TZ</c>), so that a read of the machine zone anywhere in the library shows. Without ICU, Windows does not know the IANA names;
/// a zone of the same standard offset stands in, which differs from UTC just as the real one does.
/// </remarks>
[TestClass]
[DoNotParallelize]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("NFR-NFR-232")]
[Requirement("TR-NFR-005")]
public sealed class TimeZoneMatrixTests
{
    // Late on a day, so that east of UTC it is already the next day.
    private static readonly DateTimeOffset s_now = new(2026, 1, 15, 23, 50, 0, TimeSpan.Zero);

    private static readonly (string Id, int OffsetMinutes)[] s_zones =
    [
        ("UTC", 0),
        ("America/Los_Angeles", -8 * 60),
        ("Asia/Kolkata", (5 * 60) + 30),
        ("Pacific/Chatham", (12 * 60) + 45),
    ];

    [TestMethod]
    public void FixedTimeProvider_GivesTheSameHashesInEveryTimeZone()
    {
        var hashes = new List<string>();
        try
        {
            foreach ((string id, int offset) in s_zones)
            {
                SetProcessZone(id, offset);
                hashes.Add(string.Join('\n', Outputs().Select(static output => output.Name + " " + Convert.ToHexString(SHA256.HashData(output.Data)))));
            }
        }
        finally
        {
            TimeZoneInfo.ClearCachedData();
        }

        for (int i = 1; i < hashes.Count; i++)
        {
            Assert.AreEqual(hashes[0], hashes[i], "The outputs under " + s_zones[i].Id + " differ from those under UTC.");
        }
    }

    private static void SetProcessZone(string id, int offsetMinutes)
    {
        TimeZoneInfo.ClearCachedData();
        if (!TimeZoneInfo.TryFindSystemTimeZoneById(id, out TimeZoneInfo? zone))
        {
            zone = TimeZoneInfo.CreateCustomTimeZone(id, TimeSpan.FromMinutes(offsetMinutes), id, id);
        }

        const BindingFlags Hidden = BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
        object cache = typeof(TimeZoneInfo).GetField("s_cachedData", Hidden)!.GetValue(null)!;
        cache.GetType().GetField("_localTimeZone", Hidden)!.SetValue(cache, zone);
        Assert.AreEqual(zone.Id, TimeZoneInfo.Local.Id, "The zone of the process could not be set on this runtime.");
    }

    // A deck with automatic dates, created, saved, loaded again and projected, all with the one fixed clock (whose zone is UTC).
    private static List<(string Name, byte[] Data)> Outputs()
    {
        var clock = new TestClock(s_now);
        var outputs = new List<(string Name, byte[] Data)>();
        var create = new CreateOptions { TimeProvider = clock, IdSeed = new Guid("6f1c7a52-0d0e-4f57-9d36-0c2b6f0a9e11") };
        using (var presentation = Presentation.Create(create))
        {
            Slide slide = presentation.Slides.Count > 0 ? presentation.Slides[0] : presentation.Slides.Add(presentation.Layouts[0]);
            var bounds = new Rect2D(new Length(457_200), new Length(457_200), new Length(4_000_000), new Length(500_000));
            AutoShape box = slide.Shapes.Shapes.AddTextBox(bounds);
            Paragraph paragraph = box.TextBody!.Paragraphs[0];
            _ = paragraph.AppendField(FieldType.DateTimeFormat(1), new RunProperties { Language = "en-US" });
            _ = paragraph.AppendField(FieldType.DateTimeFormat(10), new RunProperties { Language = "en-US" });
            slide.HeaderFooter.SetDateTimeVisible(true);
            slide.HeaderFooter.DateTime = DateTimeItem.Auto(FieldType.DateTimeFormat(1), "en-US");
            outputs.Add(("pptx", Save(presentation, clock)));
        }

        // The dates were evaluated, with the clock: 15 January 2026, 23:50 UTC.
        string slideXml = SlideXml(outputs[0].Data);
        StringAssert.Contains(slideXml, ">1/15/2026<", StringComparison.Ordinal);
        StringAssert.Contains(slideXml, ">23:50<", StringComparison.Ordinal);

        var load = new LoadOptions { Format = DocumentFormat.Pptx, TimeProvider = clock };
        using (var loaded = Presentation.Load(new MemoryStream(outputs[0].Data, writable: false), load))
        {
            outputs.Add(("resaved", Save(loaded, clock)));
            outputs.Add(("deckview", Encoding.UTF8.GetBytes(loaded.Describe().ToJson())));
            using var xliff = new MemoryStream();
            loaded.ExportXliff(xliff, XliffOptions.Default with { SourceLanguage = "en-US", TargetLanguage = "de-DE" });
            outputs.Add(("xliff", xliff.ToArray()));
        }

        return outputs;
    }

    private static byte[] Save(Presentation presentation, TimeProvider clock)
    {
        using var output = new MemoryStream();
        presentation.Save(output, DocumentFormat.Pptx, new SaveOptions { TimeProvider = clock });
        return output.ToArray();
    }

    private static string SlideXml(byte[] package)
    {
        using var archive = new ZipArchive(new MemoryStream(package, writable: false), ZipArchiveMode.Read);
        using var reader = new StreamReader(archive.GetEntry("ppt/slides/slide1.xml")!.Open());
        return reader.ReadToEnd();
    }
}

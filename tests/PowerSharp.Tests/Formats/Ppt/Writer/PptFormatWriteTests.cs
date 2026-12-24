// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Animation;
using PowerSharp.Equations;
using PowerSharp.Formats.Conversion;
using PowerSharp.Formats.Ppt;
using PowerSharp.Media;
using PowerSharp.Packaging.Cfb;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.RichText;
using PowerSharp.Security;
using PowerSharp.Shapes;
using PowerSharp.Tables;
using PowerSharp.Testing;
using PowerSharp.Transitions;

namespace PowerSharp.Tests.Formats.Ppt.Writer;

/// <summary>Saving whole presentations as PPT (T22.21.06): what is saved is loaded again, and what differs is in the conversion report.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PPT-310")]
[Requirement("FR-PPT-350")]
public sealed class PptFormatWriteTests
{
    // Loading gives a field with the current date the text of now, so a deck and its copy need the same time.
    private static readonly LoadOptions s_load = new() { TimeProvider = new FixedClock() };

    private const string Password = "abc";

    // What a shape of a kind that the format does not have becomes, with the code of its loss.
    private static readonly Dictionary<Type, string> s_codes = new()
    {
        [typeof(Table)] = "PS2249",
        [typeof(PowerSharp.Pictures.PictureFrame)] = "PS0102",
        [typeof(PowerSharp.SmartArt.SmartArtFrame)] = "PS2244",
        [typeof(PowerSharp.Charts.ChartFrame)] = "PS2245",
        [typeof(PowerSharp.Objects.InkShape)] = "PS2261",
        [typeof(PowerSharp.Objects.SlideZoomFrame)] = "PS2262",
        [typeof(PowerSharp.Objects.SectionZoomFrame)] = "PS2262",
        [typeof(PowerSharp.Objects.SummaryZoomFrame)] = "PS2262",
        [typeof(PowerSharp.Objects.Model3DFrame)] = "PS2263",
        [typeof(VideoFrame)] = "PS2246",
        [typeof(AudioFrame)] = "PS2246",
    };

    // A deck of each kind.
    [TestMethod]
    [DataRow("animations-effects")]
    [DataRow("animations-paragraphs")]
    [DataRow("animations-paths")]
    [DataRow("chartex-funnel")]
    [DataRow("charts-bar-line-area")]
    [DataRow("comments-legacy")]
    [DataRow("comments-threaded-legacy")]
    [DataRow("header-footer-all")]
    [DataRow("embedded-font-subset")]
    [DataRow("frames-presets")]
    [DataRow("header-footer-notes")]
    [DataRow("hyperlink-custom-show")]
    [DataRow("hyperlink-url")]
    [DataRow("math-structures-1")]
    [DataRow("odp-charts")]
    [DataRow("odp-custom-shape-types")]
    [DataRow("odp-notes-comments-settings")]
    [DataRow("odp-tables")]
    [DataRow("ole-embedded")]
    [DataRow("powerpoint-media-embedded")]
    [DataRow("powerpoint-model3d")]
    [DataRow("powersharp-objects-resaved")]
    [DataRow("ppt-animation")]
    [DataRow("ppt-basic")]
    [DataRow("ppt-links")]
    [DataRow("ppt-media")]
    [DataRow("ppt-ole")]
    [DataRow("ppt-review")]
    [DataRow("ppt-round-trip")]
    [DataRow("ppt-shape-word-art")]
    [DataRow("ppt-text-legacy")]
    [DataRow("ppt-transitions")]
    [DataRow("ppt-views")]
    [DataRow("slide-size-a4")]
    [DataRow("smartart-row")]
    [DataRow("summary-zoom")]
    [DataRow("svg-picture")]
    [DataRow("table-builtin-styles")]
    [DataRow("text-visual-features")]
    [DataRow("theme-components")]
    [DataRow("transitions-all")]
    [DataRow("variant-pptm")]
    [DataRow("warps-powerpoint")]
    public void Deck_IsSavedLoadedAndCompared(string name)
    {
        using var source = Presentation.Load(new MemoryStream(PptCorpus.LoadBytes(name), writable: false), s_load);
        long version = source.Version;

        (Presentation loaded, ConversionReport report, _) = Save(source);

        using (loaded)
        {
            Assert.AreEqual(version, source.Version);
            Assert.AreEqual(DocumentFormat.Ppt, loaded.SourceFormat);
            Assert.HasCount(source.Slides.Count, loaded.Slides);
            for (int i = 0; i < source.Slides.Count; i++)
            {
                Compare(source.Slides[i], loaded.Slides[i], report);
            }
        }
    }

    [TestMethod]
    [Requirement("FR-PPT-333")]
    public void AFileOfPowerPoint_KeepsTheStreamsThatNobodyReads()
    {
        byte[] file = PptCorpus.LoadBytes("ppt-basic");
        byte[] extended = WithStream(file, "Unknown Stream", [1, 2, 3, 4]);
        using var presentation = Presentation.Load(new MemoryStream(extended, writable: false));

        (Presentation loaded, _, byte[] written) = Save(presentation);

        using (loaded)
        {
            CollectionAssert.AreEqual((byte[])[1, 2, 3, 4], ReadStream(written, "Unknown Stream"));
        }
    }

    [TestMethod]
    public void VolumeAndStartOfMedia_AreKept()
    {
        using var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
        AudioFrame audio = slide.Shapes.Shapes.AddAudio(new byte[] { 0x52, 0x49, 0x46, 0x46, 4, 0, 0, 0, 0x57, 0x41, 0x56, 0x45 }, Box(2, 2, 3, 3), "audio/wav");
        audio.Name = "Sound";
        audio.Playback = MediaPlayback.Default with { Start = MediaStart.Automatically, Volume = MediaVolume.Low, Loop = true };

        (Presentation loaded, _, _) = Save(presentation);

        using (loaded)
        {
            MediaPlayback playback = ((AudioFrame)loaded.Slides[0].Shapes.FindByName("Sound").Single()).Playback;
            Assert.AreEqual(MediaStart.Automatically, playback.Start);
            Assert.AreEqual(MediaVolumePreset.Low, playback.Volume.NearestPreset);
            Assert.IsTrue(playback.Loop);
        }
    }

    [TestMethod]
    [Requirement("FR-PPT-351")]
    public void EveryThingThatIsLeftOut_IsInTheReport()
    {
        using var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
        ShapeCollection shapes = slide.Shapes.Shapes;
        _ = presentation.Sections.Add("Part", slide);
        Table table = shapes.AddTable(2, 2, Box(1, 1, 10, 4));
        table.SetText(0, 0, "Cell");
        AutoShape warped = shapes.AddTextBox(Box(1, 6, 10, 2), "Warped");
        warped.TextBody!.Properties.Warp = new TextWarp(TextWarpPreset.Wave1);
        AutoShape notes = slide.EnsureNotes().Shapes.Shapes.AddTextBox(Box(1, 1, 5, 5), "Formula: ");
        notes.TextBody!.Paragraphs[0].InsertItem(1, MathItem.FromContent(MathConverter.ParseLatex("x^2", display: false)));

        (Presentation loaded, ConversionReport report, _) = Save(presentation, new PptSaveOptions { WriteRoundTripRecords = false });
        loaded.Dispose();

        string[] features = [.. report.Losses.Select(static loss => loss.Code + " " + loss.Feature)];
        foreach (string feature in new[] { "PS2254 section", "PS2264 theme.roundTrip", "PS2260 math", "PS2249 table.style", "PS2250 text.warp" })
        {
            CollectionAssert.Contains(features, feature, string.Join('\n', features));
        }

        Assert.AreEqual(report.ToJson(), PptConversion.Preview(presentation, DocumentFormat.Ppt, new PptSaveOptions { WriteRoundTripRecords = false }).ToJson());
    }

    [TestMethod]
    [Requirement("FR-PPT-339")]
    public void APassword_EncryptsTheFile()
    {
        using var presentation = Presentation.Create();
        _ = presentation.Slides.Add(presentation.Masters[0].Layouts[0]).Shapes.Shapes.AddTextBox(Box(1, 1, 8, 2), "Hidden words");
        using (var password = SecretValue.FromChars(Password.AsSpan()))
        {
            presentation.Security.SetPassword(password, new EncryptionSettings { Rc4KeyBits = 128 });
        }

        using var output = new MemoryStream();
        presentation.Save(output, DocumentFormat.Ppt);
        byte[] file = output.ToArray();

        Assert.IsLessThan(0, file.AsSpan().IndexOf(System.Text.Encoding.Unicode.GetBytes("Hidden words")));
        Assert.IsLessThan(0, file.AsSpan().IndexOf("Hidden words"u8));
        _ = Assert.ThrowsExactly<EncryptedDocumentException>(() => Presentation.Load(new MemoryStream(file, writable: false)));
        using var secret = SecretValue.FromChars(Password.AsSpan());
        using var loaded = Presentation.Load(new MemoryStream(file, writable: false), new LoadOptions { Password = secret });
        Assert.IsTrue(loaded.Slides[0].Shapes.Shapes.OfType<AutoShape>().Any(static shape => shape.TextBody?.GetPlainText() == "Hidden words"));
    }

    [TestMethod]
    public void TheSlidesOfTheOptions_AreSaved()
    {
        using var presentation = Presentation.Create();
        for (int i = 1; i <= 3; i++)
        {
            _ = presentation.Slides.Add(presentation.Masters[0].Layouts[0]).Shapes.Shapes.AddTextBox(Box(1, 1, 8, 2), "Slide " + i);
        }

        using var output = new MemoryStream();
        presentation.Save(output, DocumentFormat.Pps, new SaveOptions { Slides = [presentation.Slides[1]] });
        output.Position = 0;

        using var loaded = Presentation.Load(output, new LoadOptions { Format = DocumentFormat.Pps });
        Assert.AreEqual("Slide 2", loaded.Slides.Single().Shapes.Shapes.OfType<AutoShape>().Last().TextBody!.GetPlainText());
        Assert.HasCount(3, presentation.Slides);
    }

    [TestMethod]
    [DataRow(DocumentFormat.Ppt)]
    [DataRow(DocumentFormat.Pot)]
    public async Task SaveAsync_GivesTheSameBytes_AndCanBeCancelled(DocumentFormat format)
    {
        using var presentation = Presentation.Create();
        _ = presentation.Slides.Add(presentation.Masters[0].Layouts[0]).Shapes.Shapes.AddTextBox(Box(1, 1, 8, 2), "Text");
        using var expected = new MemoryStream();
        presentation.Save(expected, format);

        using var output = new MemoryStream();
        await presentation.SaveAsync(output, format, new SaveOptions(), CancellationToken.None);
        CollectionAssert.AreEqual(expected.ToArray(), output.ToArray());

        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        using var nothing = new MemoryStream();
        _ = await Assert.ThrowsAsync<OperationCanceledException>(async () => await presentation.SaveAsync(nothing, format, new SaveOptions(), cancelled.Token));
        Assert.AreEqual(0L, nothing.Length);
    }

    // ---- Comparison ----

    private static void Compare(Slide source, Slide loaded, ConversionReport report)
    {
        string where = "slide " + source.Number + ": ";
        Assert.AreEqual(source.Hidden, loaded.Hidden, where);
        if (source.Comments.Any(static comment => comment.Replies.Count > 0))
        {
            Assert.IsTrue(report.Losses.Any(static loss => loss.Code == "PS2253"), where);
        }
        else
        {
            CollectionAssert.AreEqual(source.Comments.Select(static comment => comment.Text).ToArray(), loaded.Comments.Select(static comment => comment.Text).ToArray(), where);
        }

        if (source.Transition is { Kind: not TransitionKind.None } transition && loaded.Transition?.Kind != transition.Kind)
        {
            Assert.IsTrue(report.Losses.Any(static loss => loss.Code == "PS2247"), where + transition.Kind + " became " + loaded.Transition?.Kind);
        }

        CompareEffects(source, loaded, report, where);
        CompareShapes([.. source.Shapes.Shapes], [.. loaded.Shapes.Shapes], report, where);
        if (source.Notes is { } notes && notes.Shapes.Shapes.Count > 0)
        {
            Assert.IsNotNull(loaded.Notes, where);
            CompareShapes([.. notes.Shapes.Shapes], [.. loaded.Notes.Shapes.Shapes], report, where + "notes, ");
        }
    }

    private static void CompareEffects(Slide source, Slide loaded, ConversionReport report, string where)
    {
        int expected = source.Timing?.MainSequence?.Effects.Count ?? 0;
        if (expected != (loaded.Timing?.MainSequence?.Effects.Count ?? 0))
        {
            Assert.IsTrue(report.Losses.Any(static loss => loss.Code is "PS2248" or "PS2249"), where + expected + " effects became " + loaded.Timing?.MainSequence?.Effects.Count);
        }
    }

    private static void CompareShapes(Shape[] source, Shape[] loaded, ConversionReport report, string where)
    {
        int dropped = report.Losses.Where(static loss => loss.Severity == LossSeverity.DataLoss && s_codes.ContainsValue(loss.Code)).Sum(static loss => loss.Occurrences);
        Assert.IsTrue(source.Length == loaded.Length || (source.Length > loaded.Length && source.Length - loaded.Length <= dropped), where + source.Length + " shapes became " + loaded.Length + "\n" + report.ToJson());
        if (source.Length != loaded.Length)
        {
            string[] names = [.. loaded.Select(static shape => shape.Name)];
            source = [.. source.Where(shape => names.Contains(shape.Name))];
            Assert.HasCount(loaded.Length, source, where);
        }

        for (int i = 0; i < source.Length; i++)
        {
            Shape before = source[i];
            Shape after = loaded[i];
            string which = where + before.GetType().Name + " '" + before.Name + "': ";
            Assert.AreEqual(before.Name, after.Name, which);
            Assert.AreEqual(before.IsHidden, after.IsHidden, which);
            if (before.GetType() != after.GetType())
            {
                string code = before is AutoShape ? "PS2260" : s_codes.TryGetValue(before.GetType(), out string? known) ? known : throw new AssertFailedException(which + "became " + after.GetType().Name);
                Assert.IsTrue(report.Losses.Any(loss => loss.Code == code), which + "became " + after.GetType().Name + " without " + code);
            }

            CompareFrames(before.GetEffectiveFrame().Value, after.GetEffectiveFrame().Value, before, which);
            if (before is AutoShape { TextBody: { } text } && after is AutoShape { TextBody: { } again } && !text.Paragraphs.SelectMany(static paragraph => paragraph.Items).OfType<MathItem>().Any())
            {
                Assert.AreEqual(text.GetPlainText(), again.GetPlainText(), which);
            }

            if (before is GroupShape group && after is GroupShape copy)
            {
                CompareShapes([.. group.Shapes], [.. copy.Shapes], report, which);
            }
        }
    }

    // The format has 576 steps to an inch. The rows of a table grow with their text, which only the layout knows.
    private static void CompareFrames(ShapeFrame before, ShapeFrame after, Shape shape, string which)
    {
        const double Step = 1587.5 * 2;
        Assert.AreEqual(before.X.Emu, after.X.Emu, Step, which + "x");
        Assert.AreEqual(before.Y.Emu, after.Y.Emu, Step, which + "y");
        if (shape is not Table)
        {
            Assert.AreEqual(before.Width.Emu, after.Width.Emu, Step, which + "width");
            Assert.AreEqual(before.Height.Emu, after.Height.Emu, Step, which + "height");
        }
    }

    // ---- Files ----

    private static byte[] WithStream(byte[] file, string name, byte[] content)
    {
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(DiagnosticsSinks.Null));
        using var compound = CompoundFile.Open(new MemoryStream(file, writable: false), scope);
        compound.Root.AddStream(name).SetContent(content);
        using var output = new MemoryStream();
        compound.Save(output, new CfbWriteOptions(), scope);
        return output.ToArray();
    }

    private static byte[] ReadStream(byte[] file, string name)
    {
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(DiagnosticsSinks.Null));
        using var compound = CompoundFile.Open(new MemoryStream(file, writable: false), scope);
        using Stream stream = compound.Root.GetStream(name)!.OpenRead();
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }

    private static Rect2D Box(double x, double y, double width, double height)
    {
        return new Rect2D(Length.FromCentimeters(x), Length.FromCentimeters(y), Length.FromCentimeters(width), Length.FromCentimeters(height));
    }

    private static (Presentation Loaded, ConversionReport Report, byte[] File) Save(Presentation presentation, PptSaveOptions? options = null)
    {
        var collector = new ConversionReportCollector();
        using var output = new MemoryStream();
        presentation.Save(output, DocumentFormat.Ppt, new SaveOptions { Ppt = (options ?? new PptSaveOptions()) with { ReportCollector = collector } });
        byte[] file = output.ToArray();
        return (Presentation.Load(new MemoryStream(file, writable: false), s_load), collector.Report!, file);
    }

    private sealed class FixedClock : TimeProvider
    {
        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;

        public override DateTimeOffset GetUtcNow()
        {
            return new DateTimeOffset(2026, 3, 4, 5, 6, 7, TimeSpan.Zero);
        }
    }
}

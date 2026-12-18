// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Immutable;
using System.IO.Compression;
using System.Text;
using PowerSharp.Diagnostics;
using PowerSharp.Formats;
using PowerSharp.Formats.Pptx;
using PowerSharp.Packaging.Opc;
using PowerSharp.Packaging.Zip;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Fonts;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Progress;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Pptx;

/// <summary>
/// Tests that <c>SaveOptions.Pptx</c> composes <see cref="PptxSaveOptions"/> and that the PPTX writer honours every shared member that
/// FR-PPTX-221 lists: diagnostics, progress, layout services, fonts, the time provider, the modified time, the revision, the statistics,
/// the slide selection and the comment storage (T21.09.02, spec 21 FR-PPTX-221, IR-PPTX-004). The expected values are typed from the
/// requirement and the option documentation: the zlib levels from the mapping chosen for open question 12 (Optimal is 6 by FR-PKG-055),
/// the properties from the clocks and counters set up in each test.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PPTX-221")]
[Requirement("IR-PPTX-004")]
public sealed class SaveOptionsCompositionTests
{
    private const string Odr = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/";
    private const string Pml = "application/vnd.openxmlformats-officedocument.presentationml.";
    private const string Main = "/ppt/presentation.xml";
    private const string Master = "/ppt/slideMasters/slideMaster1.xml";
    private const string Layout = "/ppt/slideLayouts/slideLayout1.xml";
    private const string Slide1 = "/ppt/slides/slide1.xml";

    private static readonly Guid s_seed = new("5b1e9c07-2d44-4a86-b3f1-7c08e6a2d915");

    private static readonly DateTimeOffset s_created = new(2026, 3, 4, 5, 6, 7, TimeSpan.Zero);

    private static readonly DateTimeOffset s_saved = new(2026, 11, 12, 13, 14, 15, TimeSpan.Zero);

    private static readonly string[] s_targetOnly = ["deck.pptx"];

    // Entries of the deck below in order: content types, package rels, main rels, main, master rels, master, slide rels, slide, layout rels, layout.
    private static readonly int s_entryCount = 10;

    // ---- composition ------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Pptx_Default_IsADefaultPptxSaveOptions()
    {
        var options = new SaveOptions();

        Assert.AreEqual(new PptxSaveOptions(), options.Pptx);
        Assert.AreEqual(Zip64Mode.IfNecessary, options.Pptx.Zip64);
        Assert.AreEqual(CompressionLevel.Optimal, options.Pptx.Compression);
        Assert.AreEqual(OoxmlConformance.AsLoaded, options.Pptx.Conformance);
    }

    [TestMethod]
    public void With_Pptx_ComposesAndLeavesTheOriginalAndTheSharedMembersAlone()
    {
        var original = new SaveOptions { UpdateModifiedTime = true };

        SaveOptions copy = original with { Pptx = new PptxSaveOptions { Conformance = OoxmlConformance.Strict } };

        Assert.AreEqual(OoxmlConformance.Strict, copy.Pptx.Conformance);
        Assert.AreEqual(OoxmlConformance.AsLoaded, original.Pptx.Conformance);
        Assert.IsTrue(copy.UpdateModifiedTime);
        Assert.AreNotEqual(original, copy);
        Assert.AreEqual(new SaveOptions { UpdateModifiedTime = true, Pptx = new PptxSaveOptions { Conformance = OoxmlConformance.Strict } }, copy);
    }

    [TestMethod]
    public void Validate_InvalidPptx_ThrowsNamingPptxAndTheInnerMember()
    {
        var options = new SaveOptions { Pptx = new PptxSaveOptions { Zip64 = (Zip64Mode)9 } };

        ArgumentException thrown = Assert.ThrowsExactly<ArgumentException>(options.Validate);

        Assert.AreEqual("Pptx", thrown.ParamName);
        StringAssert.Contains(thrown.Message, "Zip64", StringComparison.Ordinal);
    }

    [TestMethod]
    public void Validate_NullPptx_ThrowsNamingPptx()
    {
        ArgumentException thrown = Assert.ThrowsExactly<ArgumentException>(new SaveOptions { Pptx = null! }.Validate);

        Assert.AreEqual("Pptx", thrown.ParamName);
    }

    [TestMethod]
    public void Validate_DefaultsAndEveryNewMember_Pass()
    {
        new SaveOptions().Validate();
        new SaveOptions { Fonts = FontOptions.Default with { DefaultRegularFont = "Georgia" }, Limits = ResourceLimits.Untrusted, Progress = new Progress<ProgressInfo>() }.Validate();
    }

    [TestMethod]
    public void Validate_NullFontsOrLimits_ThrowsNamingTheMember()
    {
        Assert.AreEqual("Fonts", Assert.ThrowsExactly<ArgumentException>(new SaveOptions { Fonts = null! }.Validate).ParamName);
        Assert.AreEqual("Limits", Assert.ThrowsExactly<ArgumentException>(new SaveOptions { Limits = null! }.Validate).ParamName);
    }

    [TestMethod]
    public void Validate_SlidesWithNullOrTwiceTheSameSlide_ThrowsNamingSlides()
    {
        using Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);

        Assert.AreEqual("Slides", Assert.ThrowsExactly<ArgumentException>(new SaveOptions { Slides = [slide, null!] }.Validate).ParamName);
        Assert.AreEqual("Slides", Assert.ThrowsExactly<ArgumentException>(new SaveOptions { Slides = [slide, slide] }.Validate).ParamName);
        new SaveOptions { Slides = [] }.Validate();
        new SaveOptions { Slides = [slide] }.Validate();
    }

    // ---- diagnostics, progress, time provider, limits and cancellation (the scope) ------------------------------------------------------

    [TestMethod]
    public void CreateScope_Diagnostics_ReportsReachTheSinkOfTheOptions()
    {
        var sink = new CollectingDiagnosticsSink();
        var options = new SaveOptions { Diagnostics = DiagnosticsOptions.Default with { Sink = sink } };
        using OperationScope scope = PptxWriter.CreateScope(options);

        scope.Diagnostics.Report(DiagnosticDescriptors.UnreachablePartDropped);

        Assert.HasCount(1, sink.Diagnostics);
        Assert.AreEqual("PS2113", sink.Diagnostics[0].Code.ToString());
    }

    [TestMethod]
    public void CreateScope_Diagnostics_FilterAndSuppressionOfTheOptionsApply()
    {
        var sink = new CollectingDiagnosticsSink();
        var options = new SaveOptions { Diagnostics = DiagnosticsOptions.Default with { Sink = sink, MinimumSeverity = DiagnosticSeverity.Warning } };
        using OperationScope scope = PptxWriter.CreateScope(options);

        scope.Diagnostics.Report(DiagnosticDescriptors.UnreachablePartDropped);

        Assert.IsEmpty(sink.Diagnostics, "PS2113 is information, below the minimum severity of the options.");
    }

    [TestMethod]
    public void Write_ProgressAndTimeProviderOfTheOptions_ReportOneReportPerEntryCountingParts()
    {
        var reports = new List<ProgressInfo>();
        var options = new SaveOptions { Progress = new SynchronousProgress(reports.Add), TimeProvider = new SteppingTimeProvider() };
        var settings = PptxSaveSettings.Create(NewPresentation(), options);
        using OperationScope scope = PptxWriter.CreateScope(options);

        using var output = new MemoryStream();
        PptxWriter.WritePackage(output, PartPlan.Build(null, Deck(), PackageRelationships()), new TestContent(), null, settings, scope);
        scope.Complete();

        // The clock of the options moves a second per reading, so no report is throttled: the start of the phase and one report per entry.
        Assert.HasCount(s_entryCount + 1, reports);
        Assert.IsTrue(reports.All(static r => r.Phase == ProgressPhase.Writing && r.Unit == ProgressUnit.Parts && r.Total == s_entryCount));
        Assert.AreEqual((long)s_entryCount, reports[^1].Completed);
        Assert.AreEqual(1.0, reports[^1].Fraction);
    }

    [TestMethod]
    public void CreateScope_Limits_AreThoseOfTheOptions()
    {
        var options = new SaveOptions { Limits = ResourceLimits.Untrusted };

        using OperationScope scope = PptxWriter.CreateScope(options);

        Assert.AreSame(ResourceLimits.Untrusted, scope.Limits);
        using OperationScope defaults = PptxWriter.CreateScope(new SaveOptions());
        Assert.AreSame(ResourceLimits.Server, defaults.Limits);
    }

    [TestMethod]
    public void CreateScope_TokenOfTheCaller_CancelsTheSave()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        SaveOptions options = new();
        var settings = PptxSaveSettings.Create(NewPresentation(), options);
        using OperationScope scope = PptxWriter.CreateScope(options, cancellation.Token);

        using var output = new MemoryStream();
        Assert.ThrowsExactly<OperationCanceledException>(() => PptxWriter.WritePackage(output, PartPlan.Build(null, Deck(), PackageRelationships()), new TestContent(), null, settings, scope));
    }

    [TestMethod]
    public void CreateScope_InvalidOptions_Throw()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => PptxWriter.CreateScope(null!));
        Assert.AreEqual("Pptx", Assert.ThrowsExactly<ArgumentException>(() => PptxWriter.CreateScope(new SaveOptions { Pptx = null! })).ParamName);
    }

    // ---- the ZIP container (Pptx.Zip64, Compression, ZipTimestamp) -----------------------------------------------------------------

    [TestMethod]
    [DataRow(CompressionLevel.Optimal, 6)]
    [DataRow(CompressionLevel.Fastest, 1)]
    [DataRow(CompressionLevel.SmallestSize, 9)]
    [DataRow(CompressionLevel.NoCompression, 0)]
    public void CreateZipOptions_Compression_MapsToTheZlibLevel(CompressionLevel level, int zlib)
    {
        Assert.AreEqual(zlib, PptxWriter.ToZlibLevel(level));
        Assert.AreEqual(zlib, PptxWriter.CreateZipOptions(new PptxSaveOptions { Compression = level }).CompressionLevel);
    }

    [TestMethod]
    public void ToZlibLevel_UndefinedLevel_Throws()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => PptxWriter.ToZlibLevel((CompressionLevel)7));
    }

    [TestMethod]
    [DataRow(Zip64Mode.Never)]
    [DataRow(Zip64Mode.IfNecessary)]
    [DataRow(Zip64Mode.Always)]
    public void CreateZipOptions_Zip64_PassesThroughUnchanged(Zip64Mode mode)
    {
        Assert.AreEqual(mode, PptxWriter.CreateZipOptions(new PptxSaveOptions { Zip64 = mode }).Zip64);
    }

    [TestMethod]
    public void CreateZipOptions_Default_IsTheDefaultOfChapter06()
    {
        ZipWriteOptions options = PptxWriter.CreateZipOptions(new PptxSaveOptions());

        Assert.AreEqual(6, options.CompressionLevel);
        Assert.AreEqual(Zip64Mode.IfNecessary, options.Zip64);
        Assert.AreEqual(new DateTime(1980, 1, 1), options.EntryTimestamp);
        Assert.AreEqual(ZipWriteMode.Buffered, options.Mode);
    }

    [TestMethod]
    public void CreateZipOptions_InvalidOptions_Throw()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => PptxWriter.CreateZipOptions(null!));
        Assert.AreEqual("ZipTimestamp", Assert.ThrowsExactly<ArgumentException>(() => PptxWriter.CreateZipOptions(new PptxSaveOptions { ZipTimestamp = new DateTime(1979, 12, 31) })).ParamName);
    }

    [TestMethod]
    public void Write_ZipTimestampAndCompressionOfPptx_ReachTheArchive()
    {
        var timestamp = new DateTime(2020, 5, 6, 7, 8, 10);
        long stored = ArchiveWith(new PptxSaveOptions { Compression = CompressionLevel.NoCompression, ZipTimestamp = timestamp }, out DateTime storedTime);
        long fastest = ArchiveWith(new PptxSaveOptions { Compression = CompressionLevel.Fastest }, out _);
        long smallest = ArchiveWith(new PptxSaveOptions { Compression = CompressionLevel.SmallestSize }, out _);

        Assert.AreEqual(timestamp, storedTime, "Every entry carries ZipTimestamp.");
        Assert.IsGreaterThan(fastest, stored, "Level 0 stores the entries, so the archive is larger than a deflated one.");
        Assert.IsLessThanOrEqualTo(fastest, smallest, "Level 9 compresses at least as well as level 1.");
    }

    [TestMethod]
    public void Write_NoCompression_StoresEveryEntry()
    {
        using Presentation presentation = NewPresentation();
        var settings = PptxSaveSettings.Create(presentation, new SaveOptions { Pptx = new PptxSaveOptions { Compression = CompressionLevel.NoCompression } });
        using OperationScope scope = PptxWriter.CreateScope(settings.Options);

        using var output = new MemoryStream();
        PptxWriter.WritePackage(output, PartPlan.Build(null, Deck(), PackageRelationships()), new TestContent(), null, settings, scope);

        using var archive = new ZipArchive(new MemoryStream(output.ToArray()), ZipArchiveMode.Read);
        Assert.HasCount(s_entryCount, archive.Entries);
        Assert.IsTrue(archive.Entries.All(static e => e.CompressedLength == e.Length));
    }

    [TestMethod]
    public void Save_ToAPathWithSettings_WritesTheArchiveAtomically()
    {
        string directory = Path.Combine(Path.GetTempPath(), "ps-t210902-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            string target = Path.Combine(directory, "deck.pptx");
            using Presentation presentation = NewPresentation();
            var options = new SaveOptions { Pptx = new PptxSaveOptions { ZipTimestamp = new DateTime(2024, 2, 4, 6, 8, 10) } };
            var settings = PptxSaveSettings.Create(presentation, options);
            using OperationScope scope = PptxWriter.CreateScope(options);

            PptxWriteResult result = PptxWriter.SavePackage(target, PartPlan.Build(null, Deck(), PackageRelationships()), new TestContent(), null, settings, scope);

            Assert.AreEqual(s_entryCount, result.Entries);
            Assert.AreEqual(new FileInfo(target).Length, result.BytesWritten);
            using ZipArchive archive = ZipFile.OpenRead(target);
            Assert.AreEqual(new DateTime(2024, 2, 4, 6, 8, 10), archive.Entries[0].LastWriteTime.DateTime);
            CollectionAssert.AreEqual(s_targetOnly, Directory.GetFiles(directory).Select(Path.GetFileName).ToArray(), "No temporary file is left.");
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [TestMethod]
    public void Write_NullSettings_Throws()
    {
        using OperationScope scope = PptxWriter.CreateScope(new SaveOptions());
        using var output = new MemoryStream();
        var plan = PartPlan.Build(null, Deck(), PackageRelationships());

        Assert.ThrowsExactly<ArgumentNullException>(() => PptxWriter.WritePackage(output, plan, new TestContent(), null, null!, scope));
        Assert.ThrowsExactly<ArgumentNullException>(() => PptxWriter.SavePackage("deck.pptx", plan, new TestContent(), null, null!, scope));
    }

    // ---- the planner options (Pptx.Conformance, ForceRewrite) ---------------------------------------------------------------------------

    [TestMethod]
    public void Settings_DirtyPlan_CarriesConformanceAndForceRewrite()
    {
        using Presentation presentation = NewPresentation();

        DirtyPartPlanOptions defaults = PptxSaveSettings.Create(presentation, null).DirtyPlan;
        DirtyPartPlanOptions forced = PptxSaveSettings.Create(presentation, new SaveOptions { Pptx = new PptxSaveOptions { Conformance = OoxmlConformance.Strict, ForceRewrite = true } }).DirtyPlan;

        Assert.AreEqual(OoxmlConformance.AsLoaded, defaults.Conformance);
        Assert.IsFalse(defaults.ForceRewrite);
        Assert.AreEqual(OoxmlConformance.Strict, forced.Conformance);
        Assert.IsTrue(forced.ForceRewrite);
    }

    // ---- UpdateModifiedTime, IncrementRevision, Statistics, TimeProvider --------------------------------------------------------------

    [TestMethod]
    public void Settings_DefaultOptions_LeaveTheLoadedProperties()
    {
        using Presentation presentation = LoadedLike();

        var settings = PptxSaveSettings.Create(presentation, new SaveOptions { TimeProvider = new TestClock(s_saved) });

        Assert.AreEqual(new DateTimeOffset(2025, 1, 2, 3, 4, 5, TimeSpan.FromHours(-5)), settings.Properties.Core.Modified);
        Assert.AreEqual("6", settings.Properties.Core.Revision);
        Assert.AreEqual("Grace", settings.Properties.Core.LastModifiedBy);
    }

    [TestMethod]
    public void Settings_UpdateModifiedTimeIncrementRevisionAndTimeProvider_ApplyToACopy()
    {
        using Presentation presentation = LoadedLike();
        long version = presentation.Version;
        var options = new SaveOptions { TimeProvider = new TestClock(s_saved), UpdateModifiedTime = true, LastModifiedBy = "Edsger", IncrementRevision = true };

        var settings = PptxSaveSettings.Create(presentation, options);

        Assert.AreEqual(s_saved, settings.Properties.Core.Modified, "The clock of the options gives the modified time.");
        Assert.AreEqual("Edsger", settings.Properties.Core.LastModifiedBy);
        Assert.AreEqual("7", settings.Properties.Core.Revision);
        Assert.AreSame(options.TimeProvider, settings.TimeProvider);
        Assert.AreEqual("6", presentation.Properties.Core.Revision, "The presentation is not changed.");
        Assert.AreEqual("Grace", presentation.Properties.Core.LastModifiedBy);
        Assert.AreEqual(version, presentation.Version);
    }

    [TestMethod]
    public void Settings_Statistics_FollowThePolicy()
    {
        using Presentation presentation = NewPresentation();
        _ = AddSlide(presentation);
        _ = AddSlide(presentation, hidden: true);

        var always = PptxSaveSettings.Create(presentation, new SaveOptions { Statistics = StatisticsPolicy.Always });
        var preserve = PptxSaveSettings.Create(presentation, new SaveOptions { Statistics = StatisticsPolicy.Preserve });

        Assert.AreEqual(2, always.Properties.Extended.Slides);
        Assert.AreEqual(1, always.Properties.Extended.HiddenSlides);
        Assert.IsNull(preserve.Properties.Extended.Slides);
        Assert.IsNull(presentation.Properties.Extended.Slides, "The statistics are computed on the copy.");
    }

    // ---- Slides ---------------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Settings_NoSlidesOption_SavesAllSlides()
    {
        using Presentation presentation = NewPresentation();
        _ = AddSlide(presentation);

        var settings = PptxSaveSettings.Create(presentation, new SaveOptions());

        Assert.IsTrue(settings.SavesAllSlides);
        Assert.IsEmpty(settings.SelectedSlides);
    }

    [TestMethod]
    public void Settings_Slides_AreSelectedInTheOrderOfThePresentation()
    {
        using Presentation presentation = NewPresentation();
        Slide first = AddSlide(presentation);
        _ = AddSlide(presentation);
        Slide third = AddSlide(presentation);

        var settings = PptxSaveSettings.Create(presentation, new SaveOptions { Slides = [third, first] });

        Assert.IsFalse(settings.SavesAllSlides);
        Assert.HasCount(2, settings.SelectedSlides);
        Assert.AreSame(first, settings.SelectedSlides[0]);
        Assert.AreSame(third, settings.SelectedSlides[1]);
    }

    [TestMethod]
    public void Settings_EmptySlides_SelectsNone()
    {
        using Presentation presentation = NewPresentation();
        _ = AddSlide(presentation);

        var settings = PptxSaveSettings.Create(presentation, new SaveOptions { Slides = [] });

        Assert.IsFalse(settings.SavesAllSlides);
        Assert.IsEmpty(settings.SelectedSlides);
    }

    [TestMethod]
    public void Settings_SlideOfAnotherPresentationOrARemovedSlide_Throws()
    {
        using Presentation presentation = NewPresentation();
        using Presentation other = NewPresentation();
        Slide foreign = AddSlide(other);
        Slide removed = AddSlide(presentation);
        _ = presentation.Slides.DetachItem(removed);
        _ = AddSlide(presentation);

        Assert.AreEqual("options", Assert.ThrowsExactly<ArgumentException>(() => PptxSaveSettings.Create(presentation, new SaveOptions { Slides = [foreign] })).ParamName);
        Assert.AreEqual("options", Assert.ThrowsExactly<ArgumentException>(() => PptxSaveSettings.Create(presentation, new SaveOptions { Slides = [removed] })).ParamName);
    }

    // ---- CommentStorage ---------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Settings_CommentStorage_IsThatOfThePresentation()
    {
        using Presentation created = NewPresentation();
        using Presentation legacy = NewPresentation();
        legacy.CommentStorage = CommentStorage.Legacy;
        using Presentation loaded = LoadedLike();
        loaded.CommentStorage = CommentStorage.AsLoaded;

        Assert.AreEqual(CommentStorage.Modern, PptxSaveSettings.Create(created, null).CommentStorage, "A new presentation writes modern comments (D-025).");
        Assert.AreEqual(CommentStorage.Legacy, PptxSaveSettings.Create(legacy, null).CommentStorage);
        Assert.AreEqual(CommentStorage.AsLoaded, PptxSaveSettings.Create(loaded, null).CommentStorage);
    }

    // ---- layout services and fonts ---------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Settings_Layout_IsTheLayoutServicesOfTheOptions()
    {
        using Presentation presentation = NewPresentation();
        var textFit = new FakeTextFitService();
        var options = new SaveOptions { Layout = LayoutServices.None with { TextFit = textFit, RecomputeAutofit = AutofitRecompute.Always } };

        var settings = PptxSaveSettings.Create(presentation, options);

        Assert.AreSame(options.Layout, settings.Layout);
        Assert.AreSame(textFit, settings.Layout.TextFit);
        Assert.AreEqual(AutofitRecompute.Always, settings.Layout.RecomputeAutofit);
        Assert.AreSame(LayoutServices.None, PptxSaveSettings.Create(presentation, null).Layout);
    }

    [TestMethod]
    public void Settings_Fonts_GiveTheDefaultRegularFontForTheLayoutServices()
    {
        using Presentation presentation = NewPresentation();
        FontOptions fonts = FontOptions.Default with { DefaultRegularFont = "Georgia" };

        var custom = PptxSaveSettings.Create(presentation, new SaveOptions { Fonts = fonts });
        var defaults = PptxSaveSettings.Create(presentation, null);

        Assert.AreSame(fonts, custom.Fonts);
        Assert.AreEqual("Georgia", custom.DefaultRegularFont);
        Assert.AreEqual("Calibri", defaults.DefaultRegularFont, "The default of FontOptions is Calibri (spec 12 section 3.3).");
    }

    // ---- arguments ---------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Create_InvalidArguments_Throw()
    {
        using Presentation presentation = NewPresentation();

        Assert.ThrowsExactly<ArgumentNullException>(() => PptxSaveSettings.Create(null!, null));
        Assert.AreEqual("Pptx", Assert.ThrowsExactly<ArgumentException>(() => PptxSaveSettings.Create(presentation, new SaveOptions { Pptx = new PptxSaveOptions { Macros = (MacroPolicy)5 } })).ParamName);
    }

    // ---- helpers ------------------------------------------------------------------------------------------------------------------------------

    // The size of the archive of a deck whose slide holds a large, compressible text, and the timestamp of its first entry.
    private static long ArchiveWith(PptxSaveOptions pptx, out DateTime firstEntryTime)
    {
        using Presentation presentation = NewPresentation();
        var options = new SaveOptions { Pptx = pptx };
        var settings = PptxSaveSettings.Create(presentation, options);
        using OperationScope scope = PptxWriter.CreateScope(options);
        using var output = new MemoryStream();

        PptxWriter.WritePackage(output, PartPlan.Build(null, Deck(), PackageRelationships()), new TestContent(), null, settings, scope);

        using var archive = new ZipArchive(new MemoryStream(output.ToArray()), ZipArchiveMode.Read);
        firstEntryTime = archive.Entries[0].LastWriteTime.DateTime;
        return output.Length;
    }

    private static Presentation NewPresentation()
    {
        return Presentation.Create(new CreateOptions { IdSeed = s_seed, TimeProvider = new TestClock(s_created) });
    }

    // A presentation as a reader would leave it: the properties of a file, modified a year ago, by someone else.
    private static Presentation LoadedLike()
    {
        Presentation presentation = NewPresentation();
        CoreProperties core = presentation.Properties.Core;
        core.Creator = "Ada";
        core.LastModifiedBy = "Grace";
        core.Revision = "6";
        core.Modified = new DateTimeOffset(2025, 1, 2, 3, 4, 5, TimeSpan.FromHours(-5));
        presentation.MarkLoaded();
        return presentation;
    }

    private static Slide AddSlide(Presentation presentation, bool hidden = false)
    {
        var slide = new Slide(presentation);
        presentation.PageIds.AssignNewId(slide);
        presentation.Slides.AttachLast(slide);
        slide.Hidden = hidden;
        return slide;
    }

    private static ImmutableArray<Relationship> PackageRelationships()
    {
        return [R("rId1", "officeDocument", Main)];
    }

    private static Relationship R(string id, string type, string target)
    {
        return new Relationship(id, Odr + type, target, TargetMode.Internal) { ResolvedTarget = PartName.Parse(target) };
    }

    private static PartPlanEntry Entry(string name, string contentType, PartKind kind, params Relationship[] relationships)
    {
        return new PartPlanEntry(new PlannedPart(PartName.Parse(name), contentType, [.. relationships]), kind);
    }

    // A master with one layout and one slide, none of them loaded: ten entries with the content types and the relationships parts.
    private static List<PartPlanEntry> Deck()
    {
        return
        [
            Entry(Main, Pml + "presentation.main+xml", PartKind.Presentation, R("rId1", "slideMaster", Master), R("rId2", "slide", Slide1)),
            Entry(Master, Pml + "slideMaster+xml", PartKind.SlideMaster, R("rId1", "slideLayout", Layout)),
            Entry(Layout, Pml + "slideLayout+xml", PartKind.SlideLayout, R("rId1", "slideMaster", Master)),
            Entry(Slide1, Pml + "slide+xml", PartKind.Slide, R("rId1", "slideLayout", Layout)),
        ];
    }

    /// <summary>The content of the model: a repetitive text of some 40 KB per XML part, so that the compression level shows in the size.</summary>
    private sealed class TestContent : IPptxPartContent
    {
        public void WritePart(PartPlanEntry entry, Stream output)
        {
            var text = new StringBuilder("<p:part name=\"" + entry.Name.Value + "\">");
            uint state = 12345;
            for (int i = 0; i < 6000; i++)
            {
                state = unchecked((state * 1103515245) + 12345);
                text.Append("word").Append((state >> 16) % 50).Append(' ');
            }

            output.Write(Encoding.UTF8.GetBytes(text.Append("</p:part>").ToString()));
        }

        public IBlobSource GetBlob(PartPlanEntry entry)
        {
            throw new InvalidOperationException("The deck has no binary part.");
        }
    }

    private sealed class FakeTextFitService : ITextFitService
    {
        public TextFitReport Apply(Presentation presentation, AutofitRecompute scope, CancellationToken cancellationToken)
        {
            return new TextFitReport(0, 0);
        }

        public TextFitMeasurement Measure(ModelNode textOwner, CancellationToken cancellationToken)
        {
            return new TextFitMeasurement(false, Ratio.One, Ratio.Zero, new Length(0));
        }
    }

    /// <summary>A clock that moves one second every time it is read, so that the progress throttle lets every report through.</summary>
    private sealed class SteppingTimeProvider : TimeProvider
    {
        private long _ticks;

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override DateTimeOffset GetUtcNow()
        {
            return new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero).AddTicks(GetTimestamp());
        }

        public override long GetTimestamp()
        {
            return Interlocked.Add(ref _ticks, TimeSpan.TicksPerSecond);
        }
    }

    /// <summary>A progress handler that runs on the reporting thread, unlike <see cref="Progress{T}"/>.</summary>
    private sealed class SynchronousProgress(Action<ProgressInfo> handler) : IProgress<ProgressInfo>
    {
        public void Report(ProgressInfo value)
        {
            handler(value);
        }
    }
}

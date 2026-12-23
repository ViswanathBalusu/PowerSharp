// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Text;
using PowerSharp.Formats;
using PowerSharp.Formats.Pptx;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.Repairs;
using BuilderPart = PowerSharp.Testing.Builders.OpcPart;
using OpcBuilder = PowerSharp.Testing.Builders.OpcBuilder;

namespace PowerSharp.Tests.Formats.Pptx;

/// <summary>Tests of <see cref="ThumbnailPlanner"/> and of the thumbnail part that a save writes (T21.10.01, T21.10.02), with a service that draws nothing.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("RR-PPTX-003")]
public sealed class ThumbnailPlannerTests
{
    private const string Part = "docProps/thumbnail.jpeg";
    private const string ThumbnailType = "http://schemas.openxmlformats.org/package/2006/relationships/metadata/thumbnail";

    private static readonly byte[] s_loaded = [0xFF, 0xD8, 0xFF, 0xD9];
    private static readonly byte[] s_drawn = [0xFF, 0xD8, 0xFF, 0xDB, 0x00, 0xFF, 0xD9];

    [TestMethod]
    [Requirement("FR-PPTX-210")]
    [DataRow(ThumbnailPolicy.Preserve, false, "loaded")]
    [DataRow(ThumbnailPolicy.Preserve, true, "loaded")]
    [DataRow(ThumbnailPolicy.Remove, false, "none")]
    [DataRow(ThumbnailPolicy.Remove, true, "none")]
    [DataRow(ThumbnailPolicy.Regenerate, true, "drawn")]
    [DataRow(ThumbnailPolicy.RegenerateWhenAvailable, true, "drawn")]
    [DataRow(ThumbnailPolicy.RegenerateWhenAvailable, false, "loaded")]
    public void Save_EachPolicy_KeepsRemovesOrDraws(ThumbnailPolicy policy, bool hasService, string expected)
    {
        var service = new FakeService(s_drawn);
        var sink = new CollectingDiagnosticsSink();
        using Presentation presentation = Load(Deck());

        byte[] saved = Save(presentation, policy, hasService ? service : null, sink);

        CollectionAssert.AreEqual(expected switch { "loaded" => s_loaded, "drawn" => s_drawn, _ => null }, Read(saved, Part));
        Assert.AreEqual(expected == "none" ? 0 : 1, CountRelationships(saved));
        Assert.AreEqual(expected == "drawn" ? 1 : 0, service.Calls.Count);
        Assert.IsEmpty(Codes(sink));
    }

    [TestMethod]
    [Requirement("FR-PPTX-210")]
    public void Save_RegenerateWithoutAService_FailsBeforeAnythingIsWritten()
    {
        using Presentation presentation = Load(Deck());
        using var output = new MemoryStream();

        Assert.ThrowsExactly<InvalidOperationException>(() => presentation.Save(output, DocumentFormat.Pptx, Options(ThumbnailPolicy.Regenerate, null, null)));

        Assert.AreEqual(0, output.Length);
    }

    [TestMethod]
    [Requirement("FR-PPTX-213")]
    public void Save_DrawnThumbnailOfANewDeck_HasThePartTheTypeAndTheRelationship()
    {
        using var presentation = Presentation.Create();
        _ = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);

        byte[] saved = Save(presentation, ThumbnailPolicy.RegenerateWhenAvailable, new FakeService(s_drawn));

        CollectionAssert.AreEqual(s_drawn, Read(saved, Part));
        string relationships = Encoding.UTF8.GetString(Read(saved, "_rels/.rels")!);
        StringAssert.Contains(relationships, "Type=\"" + ThumbnailType + "\"", StringComparison.Ordinal);
        StringAssert.Contains(relationships, "Target=\"docProps/thumbnail.jpeg\"", StringComparison.Ordinal);
        StringAssert.Contains(Encoding.UTF8.GetString(Read(saved, "[Content_Types].xml")!), "image/jpeg", StringComparison.Ordinal);
        using Presentation again = Load(saved);
        CollectionAssert.AreEqual(s_drawn, Read(Save(again, ThumbnailPolicy.Preserve, null), Part));
    }

    [TestMethod]
    [Requirement("FR-PPTX-213")]
    public void Save_DrawnThumbnail_ReplacesALoadedOneOfAnotherType()
    {
        using Presentation presentation = Load(Deck("/docProps/thumbnail.png", "image/png"));

        byte[] saved = Save(presentation, ThumbnailPolicy.Regenerate, new FakeService(s_drawn));

        CollectionAssert.AreEqual(s_drawn, Read(saved, Part));
        Assert.IsNull(Read(saved, "docProps/thumbnail.png"));
        Assert.AreEqual(1, CountRelationships(saved));
    }

    [TestMethod]
    [Requirement("FR-PPTX-211")]
    [DataRow(false, false, 0)]
    [DataRow(true, false, 1)]
    [DataRow(true, true, 0)]
    public void Save_Draws_TheFirstSlideThatIsNotHiddenInTheSizeOfTheSpec(bool isFirstHidden, bool isSecondHidden, int expected)
    {
        var service = new FakeService(s_drawn);
        using Presentation presentation = Load(Deck());
        presentation.Slides[0].Hidden = isFirstHidden;
        presentation.Slides[1].Hidden = isSecondHidden;

        _ = Save(presentation, ThumbnailPolicy.Regenerate, service);

        (Slide slide, ThumbnailRequest request) = service.Calls.Single();
        Assert.AreSame(presentation.Slides[expected], slide);
        Assert.AreEqual(new ThumbnailRequest(256, 85), request);
    }

    [TestMethod]
    [Requirement("FR-PPTX-210")]
    public void Save_ResultThatIsNoJpeg_KeepsTheLoadedThumbnailWithPS2122()
    {
        byte[][] results = [[], [0xFF], [0x89, 0x50, 0x4E, 0x47]];
        foreach (byte[] result in results)
        {
            var sink = new CollectingDiagnosticsSink();
            using Presentation presentation = Load(Deck());

            byte[] saved = Save(presentation, ThumbnailPolicy.Regenerate, new FakeService(result), sink);

            CollectionAssert.AreEqual(s_loaded, Read(saved, Part));
            Assert.AreEqual("PS2122", string.Join(' ', Codes(sink)));
        }
    }

    [TestMethod]
    [Requirement("FR-PPTX-212")]
    [DataRow("nothing", false)]
    [DataRow("second slide", false)]
    [DataRow("first slide", true)]
    [DataRow("layout", true)]
    [DataRow("hide first", true)]
    [DataRow("remove first", true)]
    [DataRow("remove second", false)]
    public void Save_PreservedThumbnail_ReportsPS2117WhenTheFirstSlideChanged(string edit, bool isStale)
    {
        foreach (ThumbnailPolicy policy in new[] { ThumbnailPolicy.Preserve, ThumbnailPolicy.RegenerateWhenAvailable })
        {
            var sink = new CollectingDiagnosticsSink();
            using Presentation presentation = Load(Deck());
            switch (edit)
            {
                case "first slide":
                    presentation.Slides[0].Name = "Edited";
                    break;
                case "second slide":
                    presentation.Slides[1].Name = "Edited";
                    break;
                case "layout":
                    presentation.Slides[0].Layout!.Name = "Edited";
                    break;
                case "hide first":
                    presentation.Slides[0].Hidden = true;
                    break;
                case "remove first":
                    presentation.Slides.RemoveAt(0);
                    break;
                case "remove second":
                    presentation.Slides.RemoveAt(1);
                    break;
            }

            byte[] saved = Save(presentation, policy, null, sink);

            CollectionAssert.AreEqual(s_loaded, Read(saved, Part));
            Assert.AreEqual(isStale ? "PS2117" : string.Empty, string.Join(' ', Codes(sink)));
            Assert.IsTrue(sink.Diagnostics.Where(static d => d.Code.Value == "PS2117").All(static d => d.Severity == DiagnosticSeverity.Info));
        }
    }

    [TestMethod]
    [Requirement("FR-PPTX-210")]
    public void Save_DeckWithoutThumbnail_ReportsNothing()
    {
        var sink = new CollectingDiagnosticsSink();
        using Presentation presentation = Load(new RepairDeck().Build().Build());
        presentation.Slides[0].Name = "Edited";

        byte[] saved = Save(presentation, ThumbnailPolicy.Preserve, null, sink);

        Assert.IsNull(Read(saved, Part));
        Assert.IsEmpty(Codes(sink));
    }

    [TestMethod]
    [Requirement("FR-PPTX-210")]
    public void Save_WithoutSlides_WritesNoThumbnail()
    {
        var service = new FakeService(s_drawn);
        using Presentation presentation = Load(Deck());
        presentation.Slides.RemoveAt(1);
        presentation.Slides.RemoveAt(0);

        byte[] saved = Save(presentation, ThumbnailPolicy.Regenerate, service);

        Assert.IsNull(Read(saved, Part));
        Assert.IsEmpty(service.Calls);
    }

    [TestMethod]
    [Requirement("IR-PPTX-005")]
    public void Save_ServiceThatReturnsToItsSynchronizationContext_DoesNotDeadlock()
    {
        byte[]? saved = null;
        var thread = new Thread(() =>
        {
            SynchronizationContext.SetSynchronizationContext(new BlockedContext());
            using Presentation presentation = Load(Deck());
            saved = Save(presentation, ThumbnailPolicy.Regenerate, new FakeService(s_drawn) { Delay = true });
        })
        {
            IsBackground = true,
        };
        thread.Start();

        Assert.IsTrue(thread.Join(TimeSpan.FromSeconds(60)));
        CollectionAssert.AreEqual(s_drawn, Read(saved!, Part));
    }

    [TestMethod]
    [Requirement("IR-PPTX-005")]
    public async Task SaveAsync_CancelledWhileTheServiceDraws_IsCancelled()
    {
        using var cancellation = new CancellationTokenSource();
        using Presentation presentation = Load(Deck());
        using var output = new MemoryStream();
        var service = new FakeService(s_drawn) { Cancel = cancellation };

        await Assert.ThrowsAsync<OperationCanceledException>(
            async () => await presentation.SaveAsync(output, DocumentFormat.Pptx, Options(ThumbnailPolicy.Regenerate, service, null), cancellation.Token));
    }

    private static byte[] Deck(string name = "/docProps/thumbnail.jpeg", string type = "image/jpeg")
    {
        OpcBuilder builder = new RepairDeck().Build();
        builder.AddPackageRelationship(ThumbnailType, name[1..]);
        builder.AddPart(new BuilderPart(name, type, s_loaded));
        return builder.Build();
    }

    private static Presentation Load(byte[] package)
    {
        return Presentation.Load(new MemoryStream(package, writable: false));
    }

    private static SaveOptions Options(ThumbnailPolicy policy, IThumbnailService? service, IDiagnosticsSink? sink)
    {
        var options = new SaveOptions { Pptx = new PptxSaveOptions { Thumbnail = policy }, Layout = new LayoutServices { Thumbnail = service } };
        return sink is null ? options : options with { Diagnostics = new DiagnosticsOptions { Sink = sink } };
    }

    private static byte[] Save(Presentation presentation, ThumbnailPolicy policy, IThumbnailService? service, IDiagnosticsSink? sink = null)
    {
        using var output = new MemoryStream();
        presentation.Save(output, DocumentFormat.Pptx, Options(policy, service, sink));
        return output.ToArray();
    }

    private static string[] Codes(CollectingDiagnosticsSink sink)
    {
        return [.. sink.Diagnostics.Select(static d => d.Code.Value).Where(static code => code is "PS2117" or "PS2122")];
    }

    private static byte[]? Read(byte[] package, string name)
    {
        using var zip = new ZipArchive(new MemoryStream(package));
        if (zip.GetEntry(name) is not { } entry)
        {
            return null;
        }

        using Stream content = entry.Open();
        using var copy = new MemoryStream();
        content.CopyTo(copy);
        return copy.ToArray();
    }

    private static int CountRelationships(byte[] package)
    {
        return Encoding.UTF8.GetString(Read(package, "_rels/.rels")!).Split(ThumbnailType).Length - 1;
    }

    private sealed class FakeService(byte[] result) : IThumbnailService
    {
        public List<(Slide Slide, ThumbnailRequest Request)> Calls { get; } = [];

        public bool Delay { get; init; }

        public CancellationTokenSource? Cancel { get; init; }

        public async ValueTask<ReadOnlyMemory<byte>> RenderThumbnailAsync(Slide slide, ThumbnailRequest request, CancellationToken cancellationToken)
        {
            Calls.Add((slide, request));
            if (Delay)
            {
                await Task.Delay(1, cancellationToken);
            }

            if (Cancel is not null)
            {
                await Cancel.CancelAsync();
                cancellationToken.ThrowIfCancellationRequested();
            }

            return result;
        }
    }

    // A context whose thread never runs what is posted to it, as the thread of a user interface that is blocked by the save.
    private sealed class BlockedContext : SynchronizationContext
    {
        public override void Post(SendOrPostCallback d, object? state)
        {
        }
    }
}

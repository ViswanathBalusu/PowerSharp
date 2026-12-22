// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;
using PowerSharp.Testing.Diagnostics;
using PowerSharp.Tests.Formats;

namespace PowerSharp.Tests;

/// <summary>Tests of the drop of preserved content at the save entry points (T07.29.02; FR-ARC-021).</summary>
[TestClass]
[Requirement("FR-ARC-021")]
public sealed class CrossFormatDropTests
{
    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    public async Task Save_ToAnotherFamily_ReportsEachKindOfPreservedContentOnce()
    {
        using Presentation presentation = Loaded(withAdded: true);
        using Presentation asLoaded = Loaded(withAdded: false);
        var writer = new FakePresentationWriter(DocumentFormat.Odp);
        var table = new FormatTable([], [writer]);
        var sink = new RecordingDiagnosticsSink();
        var options = new SaveOptions { Diagnostics = new DiagnosticsOptions { Sink = sink } };

        using var output = new MemoryStream();
        asLoaded.Save(output, DocumentFormat.Odp, options, table);
        int kept = sink.With("PS0102").Count;
        sink.Clear();
        presentation.Save(output, DocumentFormat.Odp, options, table);

        // The load keeps one part of the package (docProps/app.xml); the two added kinds of element, one of them twice, add two.
        Assert.IsGreaterThanOrEqualTo(1, kept);
        Assert.AreEqual(kept + 2, sink.With("PS0102").Count);

        int first = sink.Count;

        sink.Clear();
        await presentation.SaveAsync(output, DocumentFormat.Odp, options, table, CancellationToken.None);
        Assert.AreEqual(first, sink.With("PS0102").Count, "Each save reports anew.");
        Assert.AreEqual(3, writer.Calls.Count);
        Assert.AreEqual(3, presentation.Slides[0].Preserved.Count, "The model keeps its content.");
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    public void Save_ToTheSameFamily_ReportsNothing()
    {
        using Presentation presentation = Loaded(withAdded: true);
        var table = new FormatTable([], [new FakePresentationWriter(DocumentFormat.Pptm)]);
        var sink = new RecordingDiagnosticsSink();

        using var output = new MemoryStream();
        presentation.Save(output, DocumentFormat.Pptm, new SaveOptions { Diagnostics = new DiagnosticsOptions { Sink = sink } }, table);

        sink.AssertNone("PS0102");
    }

    private static Presentation Loaded(bool withAdded)
    {
        using var input = new MemoryStream(MinimalPptx.Transitional());
        var presentation = Presentation.Load(input);
        Slide slide = presentation.Slides[0];
        foreach (string name in withAdded ? (string[])["first", "first", "second"] : [])
        {
            slide.Preserved.Add(PreservedPayload.CreateXml(
                PreservedFormat.Ooxml, PreservedKind.Element, PreservedAnchor.AfterChild(0), "urn:test", name, "<t:" + name + " xmlns:t=\"urn:test\"/>", "t"));
        }

        presentation.RegisterPreservedHolder(slide);
        return presentation;
    }
}

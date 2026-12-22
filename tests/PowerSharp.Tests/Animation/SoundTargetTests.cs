// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Animation;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Resources;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;
using PowerSharp.Tests.Formats.Pptx.Animation;
using PowerSharp.Tests.Formats.Pptx.Repairs;

namespace PowerSharp.Tests.Animation;

/// <summary>Sound targets (T20.06.04).</summary>
[TestClass]
[Requirement("FR-ANI-096")]
[Requirement("FR-ANI-811")]
[Requirement("NFR-ARC-002")]
public sealed class SoundTargetTests
{
    private const string Sound = "<p:audio><p:cMediaNode><p:cTn id=\"2\"/><p:tgtEl><p:sndTgt r:embed=\"rId30\" name=\"chime.wav\" builtIn=\"1\"/></p:tgtEl></p:cMediaNode></p:audio>";

    [TestMethod]
    public void TheAudio_IsNotRead()
    {
        // The payload is not in the memory of the store, and only it has this backing.
        string timing = TimingFixtures.Timing(Sound.Replace("rId30", "rId20", StringComparison.Ordinal));
        using Presentation presentation = AnimationDeck.Load(AnimationDeck.Build(timing));
        long before = presentation.Blobs.Metrics.TotalBytesRead;

        var target = (SoundTarget)((MediaTimeNode)presentation.Slides[0].Timing!.FindNode(2)!).Target!;
        Assert.AreEqual((BlobId.Compute(AnimationDeck.Wave), "chime.wav", true), (target.Sound, target.Name, target.BuiltIn));
        TargetResolution found = target.Resolve(presentation.Slides[0]);
        Assert.IsTrue(found.IsResolved);
        Assert.IsNull(found.Shape);

        Assert.AreEqual(before, presentation.Blobs.Metrics.TotalBytesRead);
    }

    [TestMethod]
    public void AnExternalSound_IsReportedAndKept_AndNeverFetched()
    {
        OpcBuilder builder = AnimationDeck.CreateBuilder(TimingFixtures.Timing(Sound));
        _ = builder.Parts.Single(static part => part.PartName == RepairDeck.Slide1).AddRelationship(AnimationDeck.Audio, "https://example.com/chime.wav", OpcTargetMode.External, "rId30");
        var sink = new CollectingDiagnosticsSink();
        var resolver = new CountingResolver();
        using var presentation = Presentation.Load(builder.Build(), new LoadOptions { Diagnostics = new DiagnosticsOptions { Sink = sink }, Resources = resolver });

        Assert.HasCount(1, sink.Diagnostics.Where(static diagnostic => diagnostic.Code.ToString() == "PS2012"));
        var node = (MediaTimeNode)presentation.Slides[0].Timing!.FindNode(2)!;
        Assert.IsNull(node.Target);
        Assert.IsNull(node.FindFrame());
        node.Mute = true;
        byte[] saved = AnimationDeck.Save(presentation);
        Assert.Contains("<p:sndTgt r:embed=\"rId30\" name=\"chime.wav\" builtIn=\"1\"/>", AnimationDeck.Tail(saved, RepairDeck.Slide1));
        Assert.Contains("https://example.com/chime.wav", AnimationDeck.Text(saved, "/ppt/slides/_rels/slide1.xml.rels"));
        Assert.AreEqual(0, resolver.Count);
    }

    private sealed class CountingResolver : IResourceResolver
    {
        public int Count { get; private set; }

        public ValueTask<ResourceResolution> ResolveAsync(ResourceRequest request, CancellationToken cancellationToken)
        {
            Count++;
            return ValueTask.FromResult<ResourceResolution>(new ResourceResolution.NotFound());
        }
    }
}

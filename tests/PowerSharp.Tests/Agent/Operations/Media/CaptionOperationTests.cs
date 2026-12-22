// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using System.Text.Json;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Media;
using PowerSharp.Media;
using PowerSharp.Tests.Media.Captions;
using static PowerSharp.Tests.Agent.Operations.Media.MediaOps;

namespace PowerSharp.Tests.Agent.Operations.Media;

/// <summary>addCaptions, removeCaptions and generateCaptions (T15.17.05, FR-MED-413).</summary>
[TestClass]
public sealed class CaptionOperationTests
{
    [TestMethod]
    public void CaptionsAreAddedFromBothFormats_AndRemovedByIndexOrLabel()
    {
        using Presentation presentation = Deck();
        string target = Ref(Film(presentation));

        _ = Kit.Apply(presentation, Captions(target, Vtt, CaptionFileFormat.Vtt, "English")).Applied();
        _ = Kit.Apply(presentation, Captions(target, "1\n00:00:00,000 --> 00:00:01,000\nHallo\n", CaptionFileFormat.Srt, "Deutsch")).Applied();
        Assert.AreEqual("English Deutsch", Labels(presentation));
        _ = Kit.Apply(presentation, new RemoveCaptionsOperation { Target = target, Caption = new CaptionSelectorJson(JsonElement.Parse("\"English\"")) }).Applied();
        Assert.AreEqual("Deutsch", Labels(presentation));
        _ = Kit.Apply(presentation, new RemoveCaptionsOperation { Target = target, Caption = new CaptionSelectorJson(JsonElement.Parse("0")) }).Applied();
        Assert.AreEqual(string.Empty, Labels(presentation));
    }

    [TestMethod]
    public void Errors()
    {
        using Presentation presentation = Deck();
        string target = Ref(Film(presentation));

        OpError invalid = Error(presentation, Captions(target, "nothing", CaptionFileFormat.Vtt, "x"));
        Assert.AreEqual("PSA1504", invalid.Code);
        StringAssert.Contains(invalid.Message, "Line 1");
        Assert.AreEqual("PSA1514", Error(presentation, Captions(Ref(Sound(presentation)), Vtt, CaptionFileFormat.Vtt, "x")).Code);
        Assert.AreEqual("PSA3803", Error(presentation, new RemoveCaptionsOperation { Target = target, Caption = new CaptionSelectorJson(JsonElement.Parse("3")) }).Code);
        Assert.AreEqual("PSA1512", Error(presentation, new GenerateCaptionsOperation { Target = target, Label = "Auto" }).Code);
    }

    [TestMethod]
    public void GenerateCaptions_UsesTheGeneratorOfTheHost()
    {
        using Presentation presentation = Deck();
        presentation.CaptionGenerator = new FakeCaptionGenerator(static _ => Vtt);

        _ = Kit.Apply(presentation, new GenerateCaptionsOperation { Target = Ref(Film(presentation)), Label = "Auto", Language = "en" }).Applied();

        Assert.AreEqual("Auto", Labels(presentation));
    }

    [TestMethod]
    public void GenerateCaptions_InADryRun_DoesNotCallTheGenerator()
    {
        using Presentation presentation = Deck();
        presentation.CaptionGenerator = new FakeCaptionGenerator(static _ => throw new AssertFailedException("A dry run called the generator."));
        string target = Ref(Film(presentation));

        ApplyResult result = presentation.Apply(
            [new GenerateCaptionsOperation { Target = target, Label = "Auto" }, new RemoveCaptionsOperation { Target = target, Caption = new CaptionSelectorJson(JsonElement.Parse("\"Auto\"")) }],
            new ApplyOptions(DryRun: true));

        Assert.AreEqual(ApplyStatus.Applied, result.Status, string.Join("; ", result.Errors));
        Assert.AreEqual("PSA1517", result.Operations[0].Diagnostics.Single().Code);
        Assert.AreEqual(string.Empty, Labels(presentation));
        Assert.AreEqual("PSA1514", Error(presentation, new GenerateCaptionsOperation { Target = Ref(Sound(presentation)), Label = "Auto" }, new ApplyOptions(DryRun: true)).Code);
    }

    [TestMethod]
    public void DryRunAndRollback()
    {
        using Presentation dry = Deck();
        using Presentation real = Deck();
        _ = Kit.DryRunEqualsRealRun(dry, real, ApplyOptions.Default, Captions(Ref(Film(real)), Vtt, CaptionFileFormat.Vtt, "English"));

        using Presentation rejected = Deck();
        _ = Kit.RollsBack(rejected, Captions(Ref(Film(rejected)), Vtt, CaptionFileFormat.Vtt, "English"), Captions("slide:999/shape:1", Vtt, CaptionFileFormat.Vtt, "x"));
    }

    private static AddCaptionsOperation Captions(string target, string file, CaptionFileFormat format, string label)
    {
        return new AddCaptionsOperation { Target = target, Source = new MediaSourceSpecJson { DataUri = TextUri(file) }, Format = format, Label = label };
    }

    private static string Labels(Presentation presentation)
    {
        return string.Join(' ', Film(presentation).Captions.Select(static track => track.Label));
    }
}

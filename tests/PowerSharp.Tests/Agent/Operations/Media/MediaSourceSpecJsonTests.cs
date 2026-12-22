// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Media;
using PowerSharp.Media;
using static PowerSharp.Tests.Agent.Operations.Media.MediaOps;

namespace PowerSharp.Tests.Agent.Operations.Media;

/// <summary>The forms of a media source (T15.17.01).</summary>
[TestClass]
public sealed class MediaSourceSpecJsonTests
{
    [TestMethod]
    public void APathIsReadByTheResolverOfTheCaller_AndByNothingElse()
    {
        using Presentation presentation = Deck();
        var operation = new ReplaceMediaOperation { Target = Ref(Sound(presentation)), Source = new MediaSourceSpecJson { Path = "music/a.wav" } };

        Assert.AreEqual("PSA1502", Error(presentation, operation).Code);
        var options = new ApplyOptions { Resources = new MediaOps.Files(new Dictionary<string, byte[]> { ["music/a.wav"] = Wave() }) };
        _ = Kit.Apply(presentation, options, operation).Applied();

        Assert.AreEqual("audio/wav", ((EmbeddedMedia)Sound(presentation).Source).Asset.ContentType);
    }

    [TestMethod]
    public void ABlobRefNamesMediaOfThePresentation()
    {
        using Presentation presentation = Deck();
        string blob = "image:" + presentation.Media[0].Data.ToString()[..8];
        var bounds = new BoundsJson { X = LengthJson.FromEmu(0), Y = LengthJson.FromEmu(0), Width = LengthJson.FromEmu(914400), Height = LengthJson.FromEmu(914400) };

        _ = Kit.Apply(presentation, new AddMediaOperation { Parent = SlideRef(presentation), Kind = AddMediaKind.Audio, Source = new MediaSourceSpecJson { Blob = blob }, Bounds = bounds }).Applied();

        Assert.HasCount(2, presentation.Media);
        Assert.AreEqual("PSA1502", Error(presentation, new ReplaceMediaOperation { Target = Ref(Film(presentation)), Source = new MediaSourceSpecJson { Blob = "image:00000000" } }).Code);
    }

    [TestMethod]
    public void TwoMembersOrNone_AreASchemaError()
    {
        using Presentation presentation = Deck();
        string target = Ref(Film(presentation));

        Assert.AreEqual("PSA3805", Error(presentation, new ReplaceMediaOperation { Target = target, Source = new MediaSourceSpecJson() }).Code);
        Assert.AreEqual("PSA3805", Error(presentation, new ReplaceMediaOperation { Target = target, Source = new MediaSourceSpecJson { Path = "a", Link = "b" } }).Code);
    }

    [TestMethod]
    [DataRow("file:///C:/films/a.mp4")]
    [DataRow("C:\\films\\a.mp4")]
    [DataRow("\\\\server\\films\\a.mp4")]
    [DataRow("/home/films/a.mp4")]
    public void ALocalLinkNeedsPermission(string link)
    {
        using Presentation presentation = Deck();
        var source = new MediaSourceSpecJson { Link = link };

        Assert.AreEqual("PSA1506", Error(presentation, new ReplaceMediaOperation { Target = Ref(Film(presentation)), Source = source }).Code);
        _ = Kit.Apply(presentation, new ReplaceMediaOperation { Target = Ref(Film(presentation)), Source = source, AllowLocalLink = true }).Applied();

        Assert.IsInstanceOfType<LinkedMedia>(Film(presentation).Source);
    }
}

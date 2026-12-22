// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.Media;
using PowerSharp.Tests.Formats.Pptx.Objects;

namespace PowerSharp.Tests.Media;

/// <summary>Narration and origin from the recording markup (T15.14.02, FR-MED-030).</summary>
[TestClass]
public sealed class MediaOriginDetectorTests
{
    [TestMethod]
    public void MarkedMedia_IsNarrationOfASlideRecording_AndOtherMediaIsInserted()
    {
        using Presentation presentation = ObjectDecks.Load(RecordingDecks.Deck());
        MediaFrame[] media = [.. presentation.Slides[0].Shapes.Shapes.OfType<MediaFrame>()];

        Assert.IsTrue(media[0].IsNarration);
        Assert.AreEqual(MediaOrigin.SlideRecording, media[0].Origin);
        Assert.IsTrue(media[1].IsNarration);
        Assert.IsFalse(media[2].IsNarration);
        Assert.AreEqual(MediaOrigin.Inserted, media[2].Origin);
    }
}

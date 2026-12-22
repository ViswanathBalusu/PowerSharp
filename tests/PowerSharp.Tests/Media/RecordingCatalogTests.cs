// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.Media;
using PowerSharp.Tests.Formats.Pptx.Objects;

namespace PowerSharp.Tests.Media;

/// <summary>The recordings of a presentation (T15.14.04, FR-MED-223).</summary>
[TestClass]
public sealed class RecordingCatalogTests
{
    [TestMethod]
    public void Recordings_ListNarrationAndPresenterVideo_AndForgetWhatIsRemoved()
    {
        using Presentation presentation = ObjectDecks.Load(RecordingDecks.Deck());

        SlideRecording recording = presentation.Recordings.Single();

        Assert.AreSame(presentation.Slides[0], recording.Slide);
        Assert.HasCount(2, recording.Entries);
        Assert.AreEqual(RecordingKind.Narration, recording.Entries[0].Kind);
        Assert.AreEqual("Narration", recording.Entries[0].Shape.Name);
        Assert.IsNull(recording.Entries[0].Duration);
        Assert.AreEqual(RecordingKind.PresenterVideo, recording.Entries[1].Kind);
        foreach (RecordingEntry entry in recording.Entries)
        {
            presentation.Slides[0].Shapes.Shapes.Remove(entry.Shape);
        }

        Assert.IsEmpty(presentation.Recordings);
    }

    [TestMethod]
    public void APresentationWithoutRecordings_HasNone()
    {
        using Presentation presentation = ObjectDecks.Load(ObjectDecks.Plain(out _, out _));

        Assert.IsEmpty(presentation.Recordings);
    }
}

// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Media;
using PowerSharp.Objects;
using PowerSharp.Shapes;

namespace PowerSharp.Media
{
    /// <summary>What a recording of a slide is.</summary>
    /// <remarks>Maps to <c>p15:isNarration</c> ([MS-PPTX]).</remarks>
    public enum RecordingKind
    {
        /// <summary>Recorded narration, a sound.</summary>
        /// <remarks>Maps to <c>p15:isNarration</c> ([MS-PPTX]).</remarks>
        Narration = 0,

        /// <summary>Recorded video of the presenter.</summary>
        /// <remarks>Maps to <c>p15:isNarration</c> ([MS-PPTX]).</remarks>
        PresenterVideo,

        /// <summary>Ink that was drawn while the slide was recorded.</summary>
        /// <remarks>Maps to <c>p15:isNarration</c> ([MS-PPTX]).</remarks>
        Ink,
    }

    /// <summary>One recording of a slide.</summary>
    /// <remarks>Maps to <c>p15:isNarration</c> ([MS-PPTX]).</remarks>
    public sealed class RecordingEntry
    {
        internal RecordingEntry(RecordingKind kind, Shape shape, TimeSpan? duration)
        {
            Kind = kind;
            Shape = shape;
            Duration = duration;
        }

        /// <summary>Gets what the recording is.</summary>
        /// <remarks>Maps to <c>p15:isNarration</c> ([MS-PPTX]).</remarks>
        public RecordingKind Kind { get; }

        /// <summary>Gets the frame or ink shape that holds the recording; remove it to remove the recording.</summary>
        /// <remarks>Maps to <c>p15:isNarration</c> ([MS-PPTX]).</remarks>
        public Shape Shape { get; }

        /// <summary>Gets the duration that the headers of the media give, or <see langword="null"/> when they give none and for ink.</summary>
        public TimeSpan? Duration { get; }
    }

    /// <summary>The recordings of one slide.</summary>
    /// <remarks>Maps to <c>p15:isNarration</c> ([MS-PPTX]).</remarks>
    public sealed class SlideRecording
    {
        internal SlideRecording(Slide slide, IReadOnlyList<RecordingEntry> entries)
        {
            Slide = slide;
            Entries = entries;
        }

        /// <summary>Gets the slide.</summary>
        public Slide Slide { get; }

        /// <summary>Gets its recordings, in the order of its shapes.</summary>
        /// <remarks>Maps to <c>p15:isNarration</c> ([MS-PPTX]).</remarks>
        public IReadOnlyList<RecordingEntry> Entries { get; }
    }

    // FR-MED-223: what the slides hold that is marked as recorded.
    internal static class RecordingCatalog
    {
        internal static IReadOnlyList<SlideRecording> Read(Presentation presentation)
        {
            var slides = new List<SlideRecording>();
            foreach (Slide slide in presentation.Slides)
            {
                var entries = new List<RecordingEntry>();
                foreach (Shape shape in slide.Shapes.Descendants())
                {
                    switch (shape)
                    {
                        case MediaFrame frame when frame.IsNarration:
                            RecordingKind kind = frame.MediaKind == MediaKind.Video ? RecordingKind.PresenterVideo : RecordingKind.Narration;
                            entries.Add(new RecordingEntry(kind, frame, DurationOf(frame)));
                            break;
                        case InkShape ink when MediaOriginDetector.IsMarkedNarration(ink):
                            entries.Add(new RecordingEntry(RecordingKind.Ink, ink, duration: null));
                            break;
                        default:
                            break;
                    }
                }

                if (entries.Count > 0)
                {
                    slides.Add(new SlideRecording(slide, entries));
                }
            }

            return slides;
        }

        private static TimeSpan? DurationOf(MediaFrame frame)
        {
            return frame.Source.EmbeddedAsset is { } asset ? asset.Probe?.Duration ?? asset.Duration : null;
        }
    }
}

namespace PowerSharp
{
    public sealed partial class Presentation
    {
        /// <summary>Gets the recorded narration, presenter video and ink of the slides that have any, so that they can be reviewed or removed (FR-MED-223). It is read anew on each call.</summary>
        /// <remarks>Maps to <c>p15:isNarration</c> ([MS-PPTX]).</remarks>
        public IReadOnlyList<SlideRecording> Recordings => RecordingCatalog.Read(this);
    }
}

// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using PowerSharp.Media;

namespace PowerSharp.RichText;

/// <summary>Caption text of one track, where the text search finds it.</summary>
internal readonly record struct CaptionTextEntry(SlideBase Page, VideoFrame Video, CaptionTrack Track, string Text);

/// <summary>The captions that a text search looks through (FR-MED-066): the videos of the pages of its scopes, in document order. Captions are no paragraphs, so a replacement never reaches them.</summary>
internal static class CaptionTextSource
{
    internal static IEnumerable<CaptionTextEntry> Walk(Presentation presentation, TextSearchOptions options)
    {
        foreach ((SlideBase page, VideoFrame video) in TextScopeWalker.Videos(presentation, options))
        {
            foreach (CaptionTrack track in video.Captions)
            {
                if (CaptionText.Get(track) is { Length: > 0 } text)
                {
                    yield return new CaptionTextEntry(page, video, track, text);
                }
            }
        }
    }
}

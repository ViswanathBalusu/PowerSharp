// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;

namespace PowerSharp.Media;

/// <content>The replacement of the media (T15.01.06, FR-MED-026, FR-MED-027). The poster of a video and the icon of a sound are the fill of the picture, which has nothing to do with it.</content>
public abstract partial class MediaFrame
{
    // One change: the source, and the times that the new media is too short for.
    private void Replace(MediaSource source)
    {
        using var batch = ChangeBatch.Begin(this);
        ModelProperty.Set(this, ref _source, source);
        if ((source.EmbeddedAsset is { Duration: null } asset ? asset.Probe?.Duration : KnownDuration) is not { } duration)
        {
            return;
        }

        TimeSpan start = Shorter(_trim.Start, duration);
        ModelProperty.Set(this, ref _trim, new MediaTrim(start, Shorter(_trim.End, duration - start)));
        ModelProperty.Set(this, ref _fade, new MediaFade(Shorter(_fade.In, duration), Shorter(_fade.Out, duration)));
        if (_bookmarks.Any(bookmark => bookmark.Time > duration))
        {
            ModelProperty.Set(this, ref _bookmarks, new ReadOnlyCollection<MediaBookmark>([.. _bookmarks.Where(bookmark => bookmark.Time <= duration)]));
        }
    }

    private static TimeSpan Shorter(TimeSpan left, TimeSpan right)
    {
        return left < right ? left : right;
    }
}

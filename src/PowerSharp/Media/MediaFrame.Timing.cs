// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Xml;

namespace PowerSharp.Media;

/// <content>Trim, fade and bookmarks (T15.01.05, FR-MED-023 to FR-MED-025).</content>
public abstract partial class MediaFrame
{
    private static readonly ReadOnlyCollection<MediaBookmark> s_noBookmarks = new([]);

    private MediaTrim _trim;
    private MediaFade _fade;
    private ReadOnlyCollection<MediaBookmark> _bookmarks = s_noBookmarks;

    /// <summary>Gets or sets what playback leaves out (<c>p14:trim</c>).</summary>
    /// <exception cref="ArgumentOutOfRangeException">A time is negative, or both together are longer than the media, when its duration is known.</exception>
    public MediaTrim Trim
    {
        get => _trim;
        set
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value.Start, TimeSpan.Zero, nameof(value));
            ArgumentOutOfRangeException.ThrowIfLessThan(value.End, TimeSpan.Zero, nameof(value));
            if (KnownDuration is { } duration && (value.Start > duration || value.End > duration - value.Start))
            {
                throw new ArgumentOutOfRangeException(nameof(value), value, "The media is shorter than what is trimmed.");
            }

            ModelProperty.Set(this, ref _trim, value);
        }
    }

    /// <summary>Gets or sets how the media fades (<c>p14:fade</c>).</summary>
    /// <exception cref="ArgumentOutOfRangeException">A time is negative, or longer than the media, when its duration is known.</exception>
    public MediaFade Fade
    {
        get => _fade;
        set
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value.In, TimeSpan.Zero, nameof(value));
            ArgumentOutOfRangeException.ThrowIfLessThan(value.Out, TimeSpan.Zero, nameof(value));
            if (KnownDuration is { } duration && (value.In > duration || value.Out > duration))
            {
                throw new ArgumentOutOfRangeException(nameof(value), value, "The media is shorter than the fade.");
            }

            ModelProperty.Set(this, ref _fade, value);
        }
    }

    /// <summary>Gets the bookmarks (<c>p14:bmk</c>), sorted by time; those of the same time are in the order in which they were added.</summary>
    public IReadOnlyList<MediaBookmark> Bookmarks => _bookmarks;

    /// <summary>Gets the duration of the embedded media, or <see langword="null"/> when it is not known: media that was not probed, and media outside the file.</summary>
    internal TimeSpan? KnownDuration => Source.EmbeddedAsset?.Duration;

    /// <summary>Takes the times of a file, which are kept also when they do not fit the media.</summary>
    /// <param name="trim">The trim.</param>
    /// <param name="fade">The fade.</param>
    /// <param name="bookmarks">The bookmarks, sorted by time.</param>
    internal void SetTimesFromFile(MediaTrim trim, MediaFade fade, ReadOnlyCollection<MediaBookmark> bookmarks)
    {
        _trim = trim;
        _fade = fade;
        _bookmarks = bookmarks;
    }

    /// <summary>Adds a bookmark.</summary>
    /// <param name="name">The name, by which animations find the bookmark; names that differ in case are different.</param>
    /// <param name="time">The time from the start of the media, before trimming.</param>
    /// <returns>The bookmark.</returns>
    /// <exception cref="ArgumentException"><paramref name="name"/> is empty, has a character that XML does not allow, or is the name of another bookmark of the frame.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="time"/> is negative, or after the end of the media, when its duration is known.</exception>
    /// <remarks>Maps to <c>p14:bmk</c> ([MS-PPTX]).</remarks>
    public MediaBookmark AddBookmark(string name, TimeSpan time)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        ArgumentOutOfRangeException.ThrowIfLessThan(time, TimeSpan.Zero);
        if (!IsXmlText(name))
        {
            throw new ArgumentException("The name has a character that a file cannot hold.", nameof(name));
        }
        if (KnownDuration is { } duration)
        {
            ArgumentOutOfRangeException.ThrowIfGreaterThan(time, duration);
        }

        int index = _bookmarks.Count;
        for (int i = 0; i < _bookmarks.Count; i++)
        {
            if (string.Equals(_bookmarks[i].Name, name, StringComparison.Ordinal))
            {
                throw new ArgumentException("The media has a bookmark with this name.", nameof(name));
            }

            if (_bookmarks[i].Time > time && index == _bookmarks.Count)
            {
                index = i;
            }
        }

        var bookmark = new MediaBookmark(name, time);
        var bookmarks = new List<MediaBookmark>(_bookmarks);
        bookmarks.Insert(index, bookmark);
        ModelProperty.Set(this, ref _bookmarks, new ReadOnlyCollection<MediaBookmark>(bookmarks));
        return bookmark;
    }

    /// <summary>Removes a bookmark.</summary>
    /// <param name="bookmark">The bookmark.</param>
    /// <exception cref="ArgumentException"><paramref name="bookmark"/> is not one of the frame.</exception>
    /// <remarks>Maps to <c>p14:bmk</c> ([MS-PPTX]).</remarks>
    public void RemoveBookmark(MediaBookmark bookmark)
    {
        ArgumentNullException.ThrowIfNull(bookmark);
        var bookmarks = new List<MediaBookmark>(_bookmarks);
        if (!bookmarks.Remove(bookmark))
        {
            throw new ArgumentException("The bookmark is not one of this frame.", nameof(bookmark));
        }

        ModelProperty.Set(this, ref _bookmarks, new ReadOnlyCollection<MediaBookmark>(bookmarks));
    }

    private static bool IsXmlText(string text)
    {
        for (int i = 0; i < text.Length; i++)
        {
            if (!XmlConvert.IsXmlChar(text[i]) && !(i + 1 < text.Length && XmlConvert.IsXmlSurrogatePair(text[++i], text[i - 1])))
            {
                return false;
            }
        }

        return true;
    }
}

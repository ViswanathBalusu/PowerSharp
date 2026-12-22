// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Xml;
using PowerSharp.Media;

namespace PowerSharp.AgentInterface.Operations.Media;

/// <summary>One bookmark.</summary>
public sealed record MediaBookmarkJson
{
    /// <summary>Gets the name, unique in the media.</summary>
    public required string Name { get; init; }

    /// <summary>Gets the time from the start of the media in milliseconds.</summary>
    public required long Time { get; init; }
}

/// <summary>Replaces the bookmarks of a sound or video (FR-MED-412).</summary>
public sealed record SetMediaBookmarksOperation() : DeckOperation("setMediaBookmarks")
{
    /// <summary>Gets the frame.</summary>
    public required string Target { get; init; }

    /// <summary>Gets the new list; an empty one removes all.</summary>
    public required IReadOnlyList<MediaBookmarkJson> Bookmarks { get; init; }
}

internal static class SetMediaBookmarksOperations
{
    private const int MaxBookmarks = 1_000;
    private const int MaxName = 255;

    public static void Validate(SetMediaBookmarksOperation operation, ValidationContext context)
    {
        if (!MediaTargets.TryFrame(context, operation.Target, out MediaFrame? frame))
        {
            return;
        }

        if (operation.Bookmarks.Count > MaxBookmarks)
        {
            MediaOperationErrors.OutOfRange(context, "/bookmarks", "There are more than 1000 bookmarks.", "Give fewer.");
            return;
        }

        TimeSpan? duration = MediaTargets.DurationOf(frame);
        var names = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < operation.Bookmarks.Count; i++)
        {
            MediaBookmarkJson bookmark = operation.Bookmarks[i];
            string pointer = "/bookmarks/" + i.ToString(CultureInfo.InvariantCulture);
            if (bookmark.Name.Length is 0 or > MaxName || !IsXmlText(bookmark.Name) || !names.Add(bookmark.Name))
            {
                MediaOperationErrors.OutOfRange(context, pointer + "/name", "A bookmark name is 1 to 255 characters that a file can hold, and unique.", "Give each bookmark a name of its own.");
            }

            _ = MediaTargets.CheckTime(context, bookmark.Time, duration, pointer + "/time");
        }
    }

    public static void Apply(SetMediaBookmarksOperation operation, ApplyContext context)
    {
        MediaFrame frame = context.ResolveTarget<MediaFrame>(operation.Target);
        context.ReportChanged(ElementRef.Of(frame));
        while (frame.Bookmarks.Count > 0)
        {
            frame.RemoveBookmark(frame.Bookmarks[^1]);
        }

        foreach (MediaBookmarkJson bookmark in operation.Bookmarks)
        {
            _ = frame.AddBookmark(bookmark.Name, MediaTargets.Milliseconds(bookmark.Time));
        }
    }

    private static bool IsXmlText(string text)
    {
        try
        {
            _ = XmlConvert.VerifyXmlChars(text);
            return true;
        }
        catch (XmlException)
        {
            return false;
        }
    }
}

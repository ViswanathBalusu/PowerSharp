// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Text;

namespace PowerSharp.Agents.A2A;

/// <summary>
/// Collects what the agent writes, so that a client gets a few updates a second instead of one for each word (FR-AGT-255). An update has the whole message up to now under the ID
/// that it has in the thread, so each replaces the one before and none of them is missed for good.
/// </summary>
/// <param name="interval">The shortest time between two updates.</param>
/// <param name="clock">The clock.</param>
internal sealed class TextCoalescer(TimeSpan interval, TimeProvider clock)
{
    /// <summary>The longest text of an update. A message that gets longer comes as a whole at the end of the task, because every update repeats all of it.</summary>
    internal const int MaxLength = 64 * 1024;

    private const int MaxWaiting = 16;

    private readonly Queue<(string Id, string Text)> _finished = new();
    private readonly StringBuilder _text = new();
    private string? _id;
    private bool _hasNews;
    private long? _last;

    /// <summary>Gets how long the next update has to wait, or <see langword="null"/> when there is nothing to say.</summary>
    internal TimeSpan? Wait
    {
        get
        {
            if (_finished.Count == 0 && !_hasNews)
            {
                return null;
            }

            TimeSpan left = _last is { } last ? interval - clock.GetElapsedTime(last) : TimeSpan.Zero;
            return left > TimeSpan.Zero ? left : TimeSpan.Zero;
        }
    }

    /// <summary>Begins a message. What was not said yet of the one before still is.</summary>
    internal void Begin(string id)
    {
        if (_hasNews && _finished.Count < MaxWaiting)
        {
            _finished.Enqueue((_id!, _text.ToString()));
        }

        _id = id;
        _hasNews = false;
        _ = _text.Clear();
    }

    /// <summary>Adds to the message. Of one whose beginning is not known nothing is said.</summary>
    /// <param name="id">The message.</param>
    /// <param name="delta">The text.</param>
    /// <param name="isNews">Whether the client does not have it.</param>
    internal void Add(string id, string delta, bool isNews = true)
    {
        if (id != _id || _text.Length > MaxLength)
        {
            return;
        }

        _ = _text.Append(delta);
        _hasNews = _text.Length <= MaxLength && (_hasNews || isNews);
    }

    /// <summary>Takes the next update, if it is time for one.</summary>
    internal bool TryTake([NotNullWhen(true)] out string? id, [NotNullWhen(true)] out string? text)
    {
        (id, text) = (null, null);
        if (Wait != TimeSpan.Zero)
        {
            return false;
        }

        if (_finished.TryDequeue(out (string Id, string Text) finished))
        {
            (id, text) = finished;
        }
        else
        {
            (id, text) = (_id!, _text.ToString());
            _hasNews = false;
        }

        _last = clock.GetTimestamp();
        return true;
    }
}

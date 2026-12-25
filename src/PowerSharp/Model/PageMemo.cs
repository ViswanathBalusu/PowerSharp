// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;

namespace PowerSharp;

/// <summary>
/// Remembers, for one presentation, what was read from pages that did not change since, so that a check of the whole deck after an edit reads only the page that the
/// edit changed (NFR-AGT-001). The presentation reports every mutation (<see cref="PresentationVersion.Mutated"/>): one inside a slide makes stale what is known of
/// that slide, and every other one (a theme, a master, a layout, the notes, the order of the slides) what is known of all pages.
/// </summary>
/// <remarks>
/// A value may depend on the page, on what the pages share and on nothing else, and nobody may change it. Several threads can read a presentation, and with it the memo,
/// at the same time; two of them can then compute one value twice.
/// </remarks>
internal sealed class PageMemo
{
    private static readonly ConditionalWeakTable<Presentation, PageMemo> s_memos = [];

    private readonly Lock _gate = new();
    private readonly Presentation _presentation;

    // Weak on the page, so that a removed slide does not stay for what was read from it.
    private readonly ConditionalWeakTable<SlideBase, Page> _pages = [];
    private long _shared;

    private PageMemo(Presentation presentation)
    {
        _presentation = presentation;
        presentation.VersionStamp.Mutated += OnMutated;
    }

    /// <summary>Gets the memo of a presentation.</summary>
    internal static PageMemo For(Presentation presentation)
    {
        // The constructor subscribes, so that the table must not make two.
        lock (s_memos)
        {
            if (!s_memos.TryGetValue(presentation, out PageMemo? memo))
            {
                memo = new PageMemo(presentation);
                s_memos.Add(presentation, memo);
            }

            return memo;
        }
    }

    /// <summary>Gets what <paramref name="read"/> returned for the page the last time, or calls it when the page changed since.</summary>
    /// <param name="page">A page of the presentation.</param>
    /// <param name="key">What is read. The same object stands for the same function.</param>
    /// <param name="read">Reads the page. It must not change the presentation.</param>
    internal T Get<T>(SlideBase page, object key, Func<SlideBase, T> read)
        where T : class
    {
        Page known = _pages.GetValue(page, static _ => new Page());

        // The notes of a slide and all that is not below a slide of this deck have no stamp of their own: every change that is not inside one slide counts for them.
        Page? own = OwnerOf(page);
        (long Shared, long Own) stamp;
        lock (_gate)
        {
            stamp = (_shared, own?.Changes ?? 0);
            if (known.Values.TryGetValue(key, out ((long Shared, long Own) Stamp, object Value) entry) && entry.Stamp == stamp)
            {
                return (T)entry.Value;
            }
        }

        T value = read(page);
        lock (_gate)
        {
            known.Values[key] = (stamp, value);
        }

        return value;
    }

    private Page? OwnerOf(ModelNode node)
    {
        return node.SubtreeRoot is Slide slide && ReferenceEquals(slide.Owner, _presentation) ? _pages.GetValue(slide, static _ => new Page()) : null;
    }

    private void OnMutated(ChangeKind kind, object scope, ModelNode? node, ModelNode? previous, IReadOnlyList<ModelNode>? removed)
    {
        Page? page = scope is ModelNode changed ? OwnerOf(changed) : null;
        lock (_gate)
        {
            if (page is null)
            {
                _shared++;
            }
            else
            {
                page.Changes++;
            }
        }
    }

    private sealed class Page
    {
        internal long Changes { get; set; }

        internal Dictionary<object, ((long Shared, long Own) Stamp, object Value)> Values { get; } = new(ReferenceEqualityComparer.Instance);
    }
}

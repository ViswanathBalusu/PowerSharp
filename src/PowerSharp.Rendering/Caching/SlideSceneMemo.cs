// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;
using PowerSharp.Rendering.Scene;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Rendering.Caching;

/// <summary>
/// The state that a slide was built from: a stamp for what every slide depends on and one for what only this slide shows. Two equal stamps of
/// a slide mean that nothing that it draws changed in the model between them.
/// </summary>
internal readonly record struct SlideStamp(long Shared, long Own);

/// <summary>What a memo entry belongs to: the slide, how it was asked for and the fonts it was built with.</summary>
internal readonly record struct SlideMemoKey(Slide Slide, object Request, IFontProvider Fonts, long FontVersion);

/// <summary>
/// Remembers, for one presentation, what was computed for slides that did not change, so that they are not built again (FR-ENH-340). The
/// presentation reports every change (FR-ARC-031): one inside a slide advances the stamp of that slide, every other one (theme, master,
/// layout, slide size, order of the slides, document fonts) advances the shared stamp.
/// </summary>
internal sealed class SlideSceneMemo
{
    private const int MaxEntries = 8192;

    private static readonly ConditionalWeakTable<Presentation, SlideSceneMemo> s_memos = [];

    private readonly Lock _gate = new();
    private readonly Presentation _presentation;
    private readonly ConditionalWeakTable<Slide, StrongBox<long>> _own = [];
    private readonly Dictionary<SlideMemoKey, (SlideStamp Stamp, object Value)> _entries = [];
    private long _shared;
    private long _reuses;

    private SlideSceneMemo(Presentation presentation)
    {
        _presentation = presentation;
        presentation.VersionStamp.Mutated += OnMutated;
    }

    /// <summary>Gets how many times an entry stood for a slide that had not changed.</summary>
    internal long Reuses => Interlocked.Read(ref _reuses);

    internal static SlideSceneMemo For(Presentation presentation)
    {
        // The factory subscribes, so that the table must not make two.
        lock (s_memos)
        {
            if (!s_memos.TryGetValue(presentation, out SlideSceneMemo? memo))
            {
                memo = new SlideSceneMemo(presentation);
                s_memos.Add(presentation, memo);
            }

            return memo;
        }
    }

    /// <summary>
    /// Gets whether the page of a slide depends on nothing but the model, the fonts and the values of the options, so that it may be taken as
    /// unchanged without building it. A date or time field is found while building.
    /// </summary>
    internal static bool Allows(RenderOptions options)
    {
        return options is
        {
            PageLayout: SlidePageLayout,
            Overlay: null,
            Resources: null,
            Diagnostics: null,
            AnimationState: null,
            Overrides: null,
            RenderZoomTargetsLive: false,
        }
            && ReferenceEquals(options.Contributors, SceneContributors.Default);
    }

    /// <summary>Gets the stamp of a slide as it is now. Take it before building the slide.</summary>
    internal SlideStamp StampOf(Slide slide)
    {
        lock (_gate)
        {
            return new SlideStamp(_shared, _own.TryGetValue(slide, out StrongBox<long>? own) ? own.Value : 0);
        }
    }

    internal bool TryGet<T>(SlideMemoKey key, out T? value)
        where T : class
    {
        lock (_gate)
        {
            if (_entries.TryGetValue(key, out (SlideStamp Stamp, object Value) entry) && entry.Stamp == StampOf(key.Slide))
            {
                value = entry.Value as T;
                if (value is not null)
                {
                    _ = Interlocked.Increment(ref _reuses);
                    return true;
                }
            }
        }

        value = null;
        return false;
    }

    internal void Set(SlideMemoKey key, SlideStamp stamp, object value)
    {
        lock (_gate)
        {
            if (_entries.Count >= MaxEntries)
            {
                _entries.Clear();
            }

            _entries[key] = (stamp, value);
        }
    }

    private void OnMutated(ChangeKind kind, object scope, ModelNode? node, ModelNode? previous, IReadOnlyList<ModelNode>? removed)
    {
        lock (_gate)
        {
            if (scope is ModelNode changed && changed.SubtreeRoot is Slide slide && ReferenceEquals(slide.Owner, _presentation))
            {
                _own.GetValue(slide, static _ => new StrongBox<long>()).Value++;
            }
            else
            {
                _shared++;
            }
        }
    }
}

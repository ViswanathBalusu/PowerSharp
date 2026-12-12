// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Resources;

namespace PowerSharp.Export.Pdf.Reuse;

/// <summary>What the pre-pass knows about one sub-list (spec 27 FR-PDF-131, FR-PDF-136).</summary>
/// <param name="Uses">
/// The number of <c>DrawList</c> commands that draw the sub-list in the content that the document writes: the commands of the pages plus
/// the commands of the sub-lists that draw it, a shared sub-list counting once however often it is drawn and an inlined one once for each
/// time it is drawn. Saturates at <see cref="SubListUseCounter.MaxCount"/>.
/// </param>
/// <param name="ContainsTags">Whether the sub-list, or a sub-list that it draws, has a <c>BeginTag</c> command.</param>
/// <param name="IsShared">Whether the sub-list is written once as a Form XObject: it is drawn more than once and contains no structure tags.</param>
internal readonly record struct SubListUse(long Uses, bool ContainsTags, bool IsShared);

/// <summary>
/// The pre-pass of the Form XObject reuse (spec 27 section 4.8, FR-PDF-131, FR-PDF-136, SR-PDF-028): it counts how often each sub-list is
/// drawn by <c>DrawList</c> commands in the document and tells which ones are written once as a Form XObject and which ones are inlined.
/// </summary>
/// <remarks>
/// <para>
/// <b>Identity.</b> A sub-list is known by a key that <c>identify</c> returns for a page and a sub-list ID; the default key is the
/// <see cref="SubList"/> instance, so a sub-list that several pages hold as the same object, or that one page draws several times, is one
/// sub-list. A producer that can name equal content by a hash (spec 24 FR-SCN-260) passes a key function that returns the hash, and equal
/// copies on different pages are then one sub-list too. Keys that compare equal must stand for sub-lists that draw the same thing from the
/// resource tables of whichever page uses them. The counter holds the keys and the sub-lists it reached, not the pages.
/// </para>
/// <para>
/// <b>Counting.</b> <see cref="CountPage"/> adds one occurrence of a page: each <c>DrawList</c> in its command stream is a use, and each
/// sub-list that is reached for the first time is scanned for the sub-lists it draws and for <c>BeginTag</c> commands. A sub-list that is
/// drawn from a sub-list that is itself written once is written into that Form XObject once, and one that is drawn from an inlined sub-list
/// is written once for every time the parent is inlined; <see cref="SubListUse.Uses"/> counts the commands in that emitted content, so a
/// sub-list that a Form XObject draws once is inlined into it however often the Form XObject is drawn.
/// </para>
/// <para>
/// <b>Tags.</b> A sub-list that has structure tags, or draws one that has, is never shared, so that marked-content identifiers stay at page
/// level (FR-PDF-136). That is also what keeps the sub-list from being a Form XObject that a tagged page cannot refer to.
/// </para>
/// <para>An instance is not thread-safe.</para>
/// </remarks>
internal sealed class SubListUseCounter
{
    /// <summary>The value at which use counts saturate, far beyond any document and far from <see cref="long.MaxValue"/>.</summary>
    public const long MaxCount = 1L << 60;

    // A chain of sub-lists longer than this, or a cycle, is a damaged display list or a bad key function.
    private const int MaxChainDepth = 1024;

    private const byte TagsUnknown = 0;
    private const byte TagsNo = 1;
    private const byte TagsYes = 2;
    private const byte TagsVisiting = 3;

    private readonly Dictionary<object, Entry> _entries = [];
    private readonly Func<DisplayList, SubListId, object> _identify;
    private readonly Stack<Pending> _pending = new();
    private int _version;

    /// <summary>Creates a counter.</summary>
    /// <param name="identify">Returns the key of the sub-list with an ID on a page, or <see langword="null"/> for the <see cref="SubList"/> instance.</param>
    public SubListUseCounter(Func<DisplayList, SubListId, object>? identify = null)
    {
        _identify = identify ?? Identity;
    }

    /// <summary>Gets the number of distinct sub-lists reached by the pages counted so far.</summary>
    public int SubListCount => _entries.Count;

    /// <summary>Gets the number of pages counted.</summary>
    public int PageCount { get; private set; }

    /// <summary>Adds one occurrence of a page to the counts.</summary>
    /// <param name="page">The page as the backend will render it.</param>
    /// <param name="ct">Checked before the page and for every sub-list that is scanned.</param>
    /// <exception cref="ArgumentNullException"><paramref name="page"/> is <see langword="null"/>.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="ct"/> was canceled.</exception>
    public void CountPage(DisplayList page, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(page);
        ct.ThrowIfCancellationRequested();
        PageCount++;

        ReadOnlySpan<Command> commands = page.Commands;
        for (int index = 0; index < commands.Length; index++)
        {
            if (commands[index].Opcode == Opcode.DrawList)
            {
                Entry child = GetOrAdd(page, commands[index].AsDrawList(page.Payloads).SubList);
                child.RootUses = Math.Min(child.RootUses + 1, MaxCount);
                _version++;
            }
        }

        while (_pending.Count > 0)
        {
            ct.ThrowIfCancellationRequested();
            Pending next = _pending.Pop();
            Scan(next);
        }
    }

    /// <summary>Gets what is known about a sub-list of a page.</summary>
    /// <param name="page">The page that holds the sub-list in its resources.</param>
    /// <param name="id">The ID of the sub-list.</param>
    /// <returns>The use; <c>default</c> (not shared) when no counted page drew the sub-list.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="page"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The sub-lists draw each other in a cycle, or nest deeper than 1,024 levels.</exception>
    public SubListUse GetUse(DisplayList page, SubListId id)
    {
        SubListEntry? entry = Find(page, id);
        return entry is null ? default : Evaluate(entry);
    }

    /// <summary>Finds the entry of a sub-list of a page.</summary>
    /// <param name="page">The page that holds the sub-list in its resources.</param>
    /// <param name="id">The ID of the sub-list.</param>
    /// <returns>The entry, or <see langword="null"/> when no counted page drew the sub-list.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="page"/> is <see langword="null"/>.</exception>
    internal SubListEntry? Find(DisplayList page, SubListId id)
    {
        ArgumentNullException.ThrowIfNull(page);
        return _entries.TryGetValue(_identify(page, id), out Entry? entry) ? entry : null;
    }

    /// <summary>Works out the use of an entry from the counts so far.</summary>
    /// <param name="entry">An entry of this counter.</param>
    /// <returns>The use.</returns>
    /// <exception cref="InvalidOperationException">The sub-lists draw each other in a cycle, or nest deeper than 1,024 levels.</exception>
    internal SubListUse Evaluate(SubListEntry entry)
    {
        var known = (Entry)entry;
        long uses = UsesOf(known, 0);
        bool tags = ContainsTags(known, 0);
        return new SubListUse(uses, tags, !tags && uses > 1);
    }

    private static SubList Identity(DisplayList page, SubListId id)
    {
        return page.Resources.SubLists[id];
    }

    private static long Add(long left, long right)
    {
        return left > MaxCount - right ? MaxCount : left + right;
    }

    private static long Multiply(long left, long right)
    {
        return left == 0 || right == 0 ? 0 : left > MaxCount / right ? MaxCount : left * right;
    }

    private static InvalidOperationException Cycle()
    {
        return new InvalidOperationException(
            string.Create(CultureInfo.InvariantCulture, $"The sub-lists draw each other in a cycle or nest deeper than {MaxChainDepth} levels; the display list is damaged or the sub-list identities are wrong."));
    }

    private Entry GetOrAdd(DisplayList page, SubListId id)
    {
        object key = _identify(page, id);
        if (_entries.TryGetValue(key, out Entry? known))
        {
            return known;
        }

        Entry entry = new(key);
        _entries.Add(key, entry);
        _pending.Push(new Pending(entry, page, page.Resources.SubLists[id]));
        return entry;
    }

    // Finds the sub-lists that a sub-list draws, with how often, and whether it has structure tags.
    private void Scan(Pending pending)
    {
        Entry entry = pending.Entry;
        ReadOnlySpan<Command> commands = pending.SubList.Commands;
        Dictionary<Entry, int>? edges = null;
        for (int index = 0; index < commands.Length; index++)
        {
            Opcode opcode = commands[index].Opcode;
            if (opcode == Opcode.BeginTag)
            {
                entry.DirectTag = true;
            }
            else if (opcode == Opcode.DrawList)
            {
                Entry child = GetOrAdd(pending.Page, commands[index].AsDrawList(pending.SubList.Payloads).SubList);
                edges ??= [];
                edges[child] = edges.GetValueOrDefault(child) + 1;
            }
        }

        if (edges is null)
        {
            return;
        }

        foreach (KeyValuePair<Entry, int> edge in edges)
        {
            entry.Children.Add(new Edge(edge.Key, edge.Value));
            edge.Key.Parents.Add(new Edge(entry, edge.Value));
        }
    }

    private long UsesOf(Entry entry, int depth)
    {
        if (entry.UsesVersion == _version)
        {
            return entry.Uses;
        }

        if (entry.Visiting || depth > MaxChainDepth)
        {
            throw Cycle();
        }

        entry.Visiting = true;
        long uses = entry.RootUses;
        foreach (Edge parent in entry.Parents)
        {
            long parentUses = UsesOf(parent.Entry, depth + 1);

            // A shared parent is written once; any other parent is written once for each use.
            bool parentShared = !ContainsTags(parent.Entry, depth + 1) && parentUses > 1;
            uses = Add(uses, Multiply(parent.Count, parentShared ? 1 : parentUses));
        }

        entry.Visiting = false;
        entry.Uses = uses;
        entry.UsesVersion = _version;
        return uses;
    }

    private static bool ContainsTags(Entry entry, int depth)
    {
        switch (entry.TagState)
        {
            case TagsNo:
                return false;
            case TagsYes:
                return true;
            case TagsVisiting:
                throw Cycle();
            default:
                break;
        }

        if (depth > MaxChainDepth)
        {
            throw Cycle();
        }

        entry.TagState = TagsVisiting;
        bool tags = entry.DirectTag;
        foreach (Edge child in entry.Children)
        {
            tags |= ContainsTags(child.Entry, depth + 1);
        }

        entry.TagState = tags ? TagsYes : TagsNo;
        return tags;
    }

    private readonly record struct Pending(Entry Entry, DisplayList Page, SubList SubList);

    private readonly record struct Edge(Entry Entry, int Count);

    private sealed class Entry(object key) : SubListEntry
    {
        public object Key { get; } = key;

        public long RootUses { get; set; }

        public bool DirectTag { get; set; }

        public List<Edge> Children { get; } = [];

        public List<Edge> Parents { get; } = [];

        public byte TagState { get; set; } = TagsUnknown;

        public long Uses { get; set; }

        public int UsesVersion { get; set; } = -1;

        public bool Visiting { get; set; }
    }
}

/// <summary>A sub-list that a <see cref="SubListUseCounter"/> knows; the registry keeps the object number of its Form XObject here.</summary>
internal abstract class SubListEntry
{
    /// <summary>Gets or sets the object number of the Form XObject of the sub-list, or 0 while it is not written.</summary>
    public int FormObject { get; set; }
}

// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Resources;

namespace PowerSharp.Export.Svg.Writer;

/// <summary>What <see cref="SvgSharedContent"/> knows about one sub-list (spec 29 FR-SVG-033).</summary>
/// <param name="Uses">
/// The number of <c>DrawList</c> commands that draw the sub-list in the markup that the document writes: the commands of the counted pages plus those of the sub-lists that draw it, a shared
/// sub-list counting once however often it is drawn and an inlined one once for each time it is drawn. Saturates at <see cref="SvgSharedContent.MaxCount"/>.
/// </param>
/// <param name="HasIdentity">Whether the sub-list, or one that it draws, has an element marker, a structure tag or a link, which must be written once for each place it is drawn.</param>
/// <param name="IsShared">Whether the sub-list is defined once in <c>&lt;defs&gt;</c> and drawn with <c>&lt;use&gt;</c>: it is drawn more than once and has no content of <paramref name="HasIdentity"/>.</param>
internal readonly record struct SvgSubListUse(long Uses, bool HasIdentity, bool IsShared);

/// <summary>
/// The shared content of an SVG document (spec 29 FR-SVG-033): it counts how often each sub-list is drawn by <c>DrawList</c> commands and tells which ones are defined once in
/// <c>&lt;defs&gt;</c> as <c>&lt;g id="{prefix}syN"&gt;</c> and drawn with <c>&lt;use&gt;</c>, and which ones are written inline where they are drawn.
/// </summary>
/// <remarks>
/// <para>
/// <b>Decision.</b> A sub-list that is drawn more than once in the document is shared; one that is drawn once is inlined. A sub-list that is drawn from a sub-list that is itself shared is
/// written into that definition once, however often the definition is used, and one that is drawn from an inlined sub-list is written once for each time the parent is inlined;
/// <see cref="SvgSubListUse.Uses"/> counts the commands in the markup that is written, so a sub-list that a shared sub-list draws once is inlined into it. Call <see cref="CountPage"/>
/// for every page of the document (an SVG file) before the first one is emitted; a sub-list that was not counted is inlined.
/// </para>
/// <para>
/// <b>Content that is never shared.</b> A sub-list that has an element marker (<c>BeginElement</c>), a structure tag (<c>BeginTag</c>), a link or a layer with a soft mask (whose region would not be known in <c>&lt;defs&gt;</c>, FR-SVG-042), directly or in a sub-list that it draws, is inlined
/// however often it is drawn. Every shape group has an ID, a <c>data-ref</c>, accessibility attributes and the attributes of a callback of its own (FR-SVG-015, FR-SVG-016, FR-SVG-086), and a
/// <c>&lt;use&gt;</c> would repeat one group and run no callback for the copies. This is the SVG form of the rule that keeps tags out of the Form XObjects of PDF (FR-PDF-136).
/// </para>
/// <para>
/// <b>Identity.</b> A sub-list is known by a key that <c>identify</c> returns for a page and a sub-list ID; the default key is the <see cref="SubList"/> instance, so a sub-list that a page draws
/// several times, or that several pages hold as the same object, is one sub-list. Keys that compare equal must stand for sub-lists that draw the same thing from the resources of whichever
/// page uses them.
/// </para>
/// <para>
/// <b>Definition.</b> <see cref="TryUse"/> asks the caller to write the content of a shared sub-list once, at its first use, as one <c>&lt;g&gt;</c> element without an ID, and gives it to the
/// <see cref="SvgDefinitions"/>, which number it and intern it (<see cref="SvgDefinitionKind.SharedSubList"/>); a sub-list that is used from a shared one is defined first, so the order of the
/// definitions is the order of dependence. An instance is not thread-safe.
/// </para>
/// </remarks>
internal sealed class SvgSharedContent
{
    /// <summary>The value at which use counts saturate, far beyond any document and far from <see cref="long.MaxValue"/>.</summary>
    public const long MaxCount = 1L << 60;

    // A chain of sub-lists longer than this, or a cycle, is a damaged display list or a bad key function.
    private const int MaxChainDepth = 1024;

    private const byte IdentityUnknown = 0;
    private const byte IdentityNo = 1;
    private const byte IdentityYes = 2;
    private const byte IdentityVisiting = 3;

    private readonly SvgDefinitions _definitions;
    private readonly Func<DisplayList, SubListId, object> _identify;
    private readonly Dictionary<object, Entry> _entries = [];
    private readonly Stack<Pending> _pending = new();
    private int _version;

    /// <summary>Creates the shared content of a document.</summary>
    /// <param name="definitions">The definitions of the document, which receive the shared sub-lists.</param>
    /// <param name="identify">Returns the key of the sub-list with an ID on a page, or <see langword="null"/> for the <see cref="SubList"/> instance.</param>
    /// <exception cref="ArgumentNullException"><paramref name="definitions"/> is <see langword="null"/>.</exception>
    public SvgSharedContent(SvgDefinitions definitions, Func<DisplayList, SubListId, object>? identify = null)
    {
        ArgumentNullException.ThrowIfNull(definitions);
        _definitions = definitions;
        _identify = identify ?? Identity;
    }

    /// <summary>Gets the number of distinct sub-lists reached by the pages counted so far.</summary>
    public int SubListCount => _entries.Count;

    /// <summary>Gets the number of pages counted.</summary>
    public int PageCount { get; private set; }

    /// <summary>Adds one occurrence of a page to the counts.</summary>
    /// <param name="page">The page as the exporter writes it.</param>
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
            if (DrawnSubList(page, commands[index], page.Payloads) is { } drawn)
            {
                Entry child = GetOrAdd(page, drawn);
                child.RootUses = Math.Min(child.RootUses + 1, MaxCount);
                _version++;
            }
        }

        while (_pending.Count > 0)
        {
            ct.ThrowIfCancellationRequested();
            Scan(_pending.Pop());
        }
    }

    /// <summary>Gets what the counted pages say about a sub-list.</summary>
    /// <param name="page">The page that holds the sub-list in its resources.</param>
    /// <param name="id">The ID of the sub-list.</param>
    /// <returns>The use; <c>default</c> (not shared) when no counted page drew the sub-list.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="page"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The sub-lists draw each other in a cycle, or nest deeper than 1,024 levels.</exception>
    public SvgSubListUse GetUse(DisplayList page, SubListId id)
    {
        Entry? entry = Find(page, id);
        return entry is null ? default : Evaluate(entry);
    }

    /// <summary>
    /// Asks for the definition of a sub-list that is about to be drawn: when the sub-list is shared, defines it if this is its first use and gives its ID.
    /// </summary>
    /// <param name="page">The page that holds the sub-list in its resources.</param>
    /// <param name="id">The ID of the sub-list.</param>
    /// <param name="define">
    /// Writes the content of the sub-list and returns it as one closed <c>&lt;g&gt;</c> element without an <c>id</c>, or <see langword="null"/> when the sub-list draws nothing. It is called once for each
    /// shared sub-list, and may call <see cref="TryUse"/> for the sub-lists that this one draws.
    /// </param>
    /// <param name="definitionId">The ID of the definition, <c>{prefix}sy{n}</c>, or <see langword="null"/> when the sub-list is not shared or draws nothing.</param>
    /// <returns><see langword="true"/> when the sub-list is shared: the caller draws it with <c>&lt;use&gt;</c> when <paramref name="definitionId"/> is not <see langword="null"/>, and writes nothing when it is.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="page"/> or <paramref name="define"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The sub-lists draw each other in a cycle, or nest deeper than 1,024 levels.</exception>
    public bool TryUse(DisplayList page, SubListId id, Func<SvgPageBuffer?> define, out string? definitionId)
    {
        ArgumentNullException.ThrowIfNull(define);
        definitionId = null;
        Entry? entry = Find(page, id);
        if (entry is null || !Evaluate(entry).IsShared)
        {
            return false;
        }

        if (!entry.Defined)
        {
            SvgPageBuffer? content = define();
            entry.DefinitionId = content is null ? null : _definitions.GetOrAdd(SvgDefinitionKind.SharedSubList, content);
            entry.Defined = true;
        }

        definitionId = entry.DefinitionId;
        return true;
    }

    private static SubList Identity(DisplayList page, SubListId id)
    {
        return page.Resources.SubLists[id];
    }

    // The sub-list of a DrawList, or the content of a vector image.
    private static SubListId? DrawnSubList(DisplayList page, Command command, CommandPayloads payloads)
    {
        return command.Opcode switch
        {
            Opcode.DrawList => command.AsDrawList(payloads).SubList,
            Opcode.DrawImage => (page.Resources[command.AsDrawImage(payloads).Image] as ImageResource)?.VectorContent,
            _ => null,
        };
    }

    // The effects of a layer are measured on the page, and an island is rendered for one place.
    private static bool DependsOnPlace(in LayerParams layer)
    {
        return layer.Mask is not null || layer.Effects is { IsEmpty: false } || layer.Blend != BlendMode.Normal || layer.Composite != CompositeOperator.SourceOver;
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

    private Entry? Find(DisplayList page, SubListId id)
    {
        ArgumentNullException.ThrowIfNull(page);
        return _entries.TryGetValue(_identify(page, id), out Entry? entry) ? entry : null;
    }

    private SvgSubListUse Evaluate(Entry entry)
    {
        long uses = UsesOf(entry, 0);
        bool identity = HasIdentity(entry, 0);
        return new SvgSubListUse(uses, identity, !identity && uses > 1);
    }

    private Entry GetOrAdd(DisplayList page, SubListId id)
    {
        object key = _identify(page, id);
        if (_entries.TryGetValue(key, out Entry? known))
        {
            return known;
        }

        var entry = new Entry();
        _entries.Add(key, entry);
        _pending.Push(new Pending(entry, page, page.Resources.SubLists[id]));
        return entry;
    }

    // Finds the sub-lists that a sub-list draws, with how often, and whether it has content that must not be shared.
    private void Scan(Pending pending)
    {
        Entry entry = pending.Entry;
        ReadOnlySpan<Command> commands = pending.SubList.Commands;
        Dictionary<Entry, int>? edges = null;
        for (int index = 0; index < commands.Length; index++)
        {
            Opcode opcode = commands[index].Opcode;
            if (opcode is Opcode.BeginElement or Opcode.BeginTag or Opcode.Link
                || (opcode == Opcode.PushLayer && DependsOnPlace(commands[index].AsPushLayer(pending.SubList.Payloads).Parameters)))
            {
                // A soft mask is written with a region that depends on where its layer is drawn (FR-SVG-042), so it is written where it is drawn.
                entry.DirectIdentity = true;
            }
            else if (DrawnSubList(pending.Page, commands[index], pending.SubList.Payloads) is { } drawn)
            {
                Entry child = GetOrAdd(pending.Page, drawn);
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
            bool parentShared = !HasIdentity(parent.Entry, depth + 1) && parentUses > 1;
            uses = Add(uses, Multiply(parent.Count, parentShared ? 1 : parentUses));
        }

        entry.Visiting = false;
        entry.Uses = uses;
        entry.UsesVersion = _version;
        return uses;
    }

    private static bool HasIdentity(Entry entry, int depth)
    {
        switch (entry.IdentityState)
        {
            case IdentityNo:
                return false;
            case IdentityYes:
                return true;
            case IdentityVisiting:
                throw Cycle();
            default:
                break;
        }

        if (depth > MaxChainDepth)
        {
            throw Cycle();
        }

        entry.IdentityState = IdentityVisiting;
        bool identity = entry.DirectIdentity;
        foreach (Edge child in entry.Children)
        {
            identity |= HasIdentity(child.Entry, depth + 1);
        }

        entry.IdentityState = identity ? IdentityYes : IdentityNo;
        return identity;
    }

    private readonly record struct Pending(Entry Entry, DisplayList Page, SubList SubList);

    private readonly record struct Edge(Entry Entry, int Count);

    private sealed class Entry
    {
        public long RootUses { get; set; }

        public bool DirectIdentity { get; set; }

        public List<Edge> Children { get; } = [];

        public List<Edge> Parents { get; } = [];

        public byte IdentityState { get; set; } = IdentityUnknown;

        public long Uses { get; set; }

        public int UsesVersion { get; set; } = -1;

        public bool Visiting { get; set; }

        public bool Defined { get; set; }

        public string? DefinitionId { get; set; }
    }
}

// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Runtime.CompilerServices;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Pptx.Themes;
using PowerSharp.Formatting;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Themes;

/// <summary>
/// The four style lists of a theme that style references pick from (<c>a:fmtScheme</c>, ECMA-376 part 1 section 20.1.4.1.14, spec 08
/// sections 3.3 and 4.4, FR-THM-060, FR-THM-061, FR-THM-064, INV-THM-3): the fill styles, the line styles, the effect styles and the
/// background fill styles, each with its own entries, a name, and nothing else.
/// </summary>
/// <remarks>
/// <para>
/// The entries are the records of chapter 10, with their <c>phClr</c> color references unresolved (FR-THM-063). The scheme holds each entry as the XML of its element, which is
/// written back unchanged until the entry is replaced; a replacement keeps the unknown content of the entry it replaces where both are of the same kind.
/// </para>
/// <para>
/// A new scheme has an empty name and three neutral entries per list that use <c>phClr</c> (a solid fill of the placeholder color,
/// lines of 0.5, 1 and 1.5 points, and effect styles without effects), so that the lists always hold the three entries that
/// INV-THM-3 asks for. Removing an entry that would leave fewer than three throws <see cref="InvalidOperationException"/>;
/// a list that a file holds with fewer entries is kept as read (FR-THM-061).
/// </para>
/// <para>
/// The number of entries per list is limited by <c>MaxFormatStylesPerList</c> (1000 unless the reader of a file was given another
/// limit); adding one beyond it throws <see cref="ResourceLimitExceededException"/>.
/// </para>
/// </remarks>
public sealed class FormatScheme : ModelNode
{
    // The neutral entries of a new scheme; payloads are immutable, so every scheme shares them. The widths are the DrawingML defaults
    // of half a point, one point and one and a half points in EMU.
    private static readonly PreservedPayload[] s_defaultFills =
    [
        ThemeXml.Entry("solidFill", "<a:solidFill xmlns:a=\"" + ThemeXml.DrawingMlNamespace + "\"><a:schemeClr val=\"phClr\"/></a:solidFill>"),
        ThemeXml.Entry("solidFill", "<a:solidFill xmlns:a=\"" + ThemeXml.DrawingMlNamespace + "\"><a:schemeClr val=\"phClr\"/></a:solidFill>"),
        ThemeXml.Entry("solidFill", "<a:solidFill xmlns:a=\"" + ThemeXml.DrawingMlNamespace + "\"><a:schemeClr val=\"phClr\"/></a:solidFill>"),
    ];

    private static readonly PreservedPayload[] s_defaultLines =
    [
        DefaultLine(6350),
        DefaultLine(12700),
        DefaultLine(19050),
    ];

    private static readonly PreservedPayload[] s_defaultEffects =
    [
        DefaultEffect(),
        DefaultEffect(),
        DefaultEffect(),
    ];

    private static readonly long s_defaultMaxStyles = new ResourceLimits().MaxFormatStylesPerList;

    private readonly List<PreservedPayload> _fills = [];
    private readonly List<PreservedPayload> _lines = [];
    private readonly List<PreservedPayload> _effects = [];
    private readonly List<PreservedPayload> _backgrounds = [];
    private readonly StyleView<Fill> _fillsView;
    private readonly StyleView<LineProperties> _linesView;
    private readonly StyleView<EffectStyle> _effectsView;
    private readonly StyleView<Fill> _backgroundsView;
    private readonly FormatStyleEntryCache _records = new();
    private string _name = string.Empty;

    /// <summary>Initializes a scheme with an empty name and the neutral entries described in the remarks of the type.</summary>
    public FormatScheme()
    {
        _fillsView = new StyleView<Fill>(this, FormatStyleList.Fill);
        _linesView = new StyleView<LineProperties>(this, FormatStyleList.Line);
        _effectsView = new StyleView<EffectStyle>(this, FormatStyleList.Effect);
        _backgroundsView = new StyleView<Fill>(this, FormatStyleList.BackgroundFill);
        _fills.AddRange(s_defaultFills);
        _lines.AddRange(s_defaultLines);
        _effects.AddRange(s_defaultEffects);
        _backgrounds.AddRange(s_defaultFills);
        MaxStylesPerList = s_defaultMaxStyles;
    }

    /// <summary>
    /// Gets or sets the name (<c>a:fmtScheme@name</c>), kept as given. It may be empty, never <see langword="null"/>.
    /// </summary>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
    public string Name
    {
        get => _name;
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            if (ModelProperty.Set(this, ref _name, value))
            {
                ThemeEdits.Note(this);
            }
        }
    }

    /// <summary>Gets the fill styles (<c>a:fillStyleLst</c>) in file order; style index 1 is the first entry.</summary>
    public IReadOnlyList<Fill> FillStyles => _fillsView;

    /// <summary>Gets the line styles (<c>a:lnStyleLst</c>) in file order.</summary>
    public IReadOnlyList<LineProperties> LineStyles => _linesView;

    /// <summary>Gets the effect styles (<c>a:effectStyleLst</c>) in file order.</summary>
    public IReadOnlyList<EffectStyle> EffectStyles => _effectsView;

    /// <summary>Gets the background fill styles (<c>a:bgFillStyleLst</c>) in file order; style index 1001 is the first entry.</summary>
    public IReadOnlyList<Fill> BackgroundFillStyles => _backgroundsView;

    // A list as records: the entries are read when they are asked for.
    private sealed class StyleView<T>(FormatScheme scheme, FormatStyleList list) : IReadOnlyList<T>
    {
        public int Count => scheme.List(list).Count;

        public T this[int index] => (T)scheme.Read(list, index).Value;

        public IEnumerator<T> GetEnumerator()
        {
            for (int i = 0; i < Count; i++)
            {
                yield return this[i];
            }
        }

        IEnumerator IEnumerable.GetEnumerator()
        {
            return GetEnumerator();
        }
    }

    /// <summary>Gets or sets the most entries a list may hold (<c>MaxFormatStylesPerList</c>); the readers set it from the limits of the load.</summary>
    internal long MaxStylesPerList { get; set; }

    /// <inheritdoc/>
    internal override string DiagnosticName => "FormatScheme '" + _name + "'";

    /// <summary>Replaces the fill style at <paramref name="index"/>.</summary>
    /// <param name="index">The zero-based position.</param>
    /// <param name="fill">The fill.</param>
    /// <exception cref="ArgumentNullException"><paramref name="fill"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is negative or not less than the number of entries.</exception>
    /// <exception cref="ArgumentException">A picture of the value is not an image of the presentation of the theme.</exception>
    public void SetFillStyle(int index, Fill fill)
    {
        Replace(FormatStyleList.Fill, index, fill);
    }

    /// <summary>Appends a fill style.</summary>
    /// <param name="fill">The fill.</param>
    /// <exception cref="ArgumentNullException"><paramref name="fill"/> is <see langword="null"/>.</exception>
    /// <exception cref="ResourceLimitExceededException">The list already holds the most entries it may.</exception>
    /// <exception cref="ArgumentException">A picture of the value is not an image of the presentation of the theme.</exception>
    public void AddFillStyle(Fill fill)
    {
        Append(FormatStyleList.Fill, fill);
    }

    /// <summary>Removes the fill style at <paramref name="index"/>; the entries after it move one step forward.</summary>
    /// <param name="index">The zero-based position.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is negative or not less than the number of entries.</exception>
    /// <exception cref="InvalidOperationException">The list would hold fewer than three entries (INV-THM-3). Nothing changes.</exception>
    public void RemoveFillStyleAt(int index)
    {
        RemoveEntryAt(_fills, index, "fill");
    }

    /// <summary>Replaces the line style at <paramref name="index"/>.</summary>
    /// <param name="index">The zero-based position.</param>
    /// <param name="line">The line.</param>
    /// <exception cref="ArgumentNullException"><paramref name="line"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is negative or not less than the number of entries.</exception>
    /// <exception cref="ArgumentException">A picture of the value is not an image of the presentation of the theme.</exception>
    public void SetLineStyle(int index, LineProperties line)
    {
        Replace(FormatStyleList.Line, index, line);
    }

    /// <summary>Appends a line style.</summary>
    /// <param name="line">The line.</param>
    /// <exception cref="ArgumentNullException"><paramref name="line"/> is <see langword="null"/>.</exception>
    /// <exception cref="ResourceLimitExceededException">The list already holds the most entries it may.</exception>
    /// <exception cref="ArgumentException">A picture of the value is not an image of the presentation of the theme.</exception>
    public void AddLineStyle(LineProperties line)
    {
        Append(FormatStyleList.Line, line);
    }

    /// <summary>Removes the line style at <paramref name="index"/>; the entries after it move one step forward.</summary>
    /// <param name="index">The zero-based position.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is negative or not less than the number of entries.</exception>
    /// <exception cref="InvalidOperationException">The list would hold fewer than three entries (INV-THM-3). Nothing changes.</exception>
    public void RemoveLineStyleAt(int index)
    {
        RemoveEntryAt(_lines, index, "line");
    }

    /// <summary>Replaces the effect style at <paramref name="index"/>.</summary>
    /// <param name="index">The zero-based position.</param>
    /// <param name="style">The effect style.</param>
    /// <exception cref="ArgumentNullException"><paramref name="style"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is negative or not less than the number of entries.</exception>
    /// <exception cref="ArgumentException">A picture of the value is not an image of the presentation of the theme.</exception>
    public void SetEffectStyle(int index, EffectStyle style)
    {
        Replace(FormatStyleList.Effect, index, style);
    }

    /// <summary>Appends an effect style.</summary>
    /// <param name="style">The effect style.</param>
    /// <exception cref="ArgumentNullException"><paramref name="style"/> is <see langword="null"/>.</exception>
    /// <exception cref="ResourceLimitExceededException">The list already holds the most entries it may.</exception>
    /// <exception cref="ArgumentException">A picture of the value is not an image of the presentation of the theme.</exception>
    public void AddEffectStyle(EffectStyle style)
    {
        Append(FormatStyleList.Effect, style);
    }

    /// <summary>Removes the effect style at <paramref name="index"/>; the entries after it move one step forward.</summary>
    /// <param name="index">The zero-based position.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is negative or not less than the number of entries.</exception>
    /// <exception cref="InvalidOperationException">The list would hold fewer than three entries (INV-THM-3). Nothing changes.</exception>
    public void RemoveEffectStyleAt(int index)
    {
        RemoveEntryAt(_effects, index, "effect");
    }

    /// <summary>Replaces the background fill style at <paramref name="index"/>.</summary>
    /// <param name="index">The zero-based position.</param>
    /// <param name="fill">The fill.</param>
    /// <exception cref="ArgumentNullException"><paramref name="fill"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is negative or not less than the number of entries.</exception>
    /// <exception cref="ArgumentException">A picture of the value is not an image of the presentation of the theme.</exception>
    public void SetBackgroundFillStyle(int index, Fill fill)
    {
        Replace(FormatStyleList.BackgroundFill, index, fill);
    }

    /// <summary>Appends a background fill style.</summary>
    /// <param name="fill">The fill.</param>
    /// <exception cref="ArgumentNullException"><paramref name="fill"/> is <see langword="null"/>.</exception>
    /// <exception cref="ResourceLimitExceededException">The list already holds the most entries it may.</exception>
    /// <exception cref="ArgumentException">A picture of the value is not an image of the presentation of the theme.</exception>
    public void AddBackgroundFillStyle(Fill fill)
    {
        Append(FormatStyleList.BackgroundFill, fill);
    }

    /// <summary>Removes the background fill style at <paramref name="index"/>; the entries after it move one step forward.</summary>
    /// <param name="index">The zero-based position.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is negative or not less than the number of entries.</exception>
    /// <exception cref="InvalidOperationException">The list would hold fewer than three entries (INV-THM-3). Nothing changes.</exception>
    public void RemoveBackgroundFillStyleAt(int index)
    {
        RemoveEntryAt(_backgrounds, index, "background fill");
    }

    /// <summary>
    /// Creates a detached scheme with the same name, the same entries in every list and the same preserved content (FR-THM-002).
    /// Entries are immutable, so the copy shares them without being coupled to this scheme.
    /// </summary>
    /// <returns>The copy, which has no owner.</returns>
    public FormatScheme Clone()
    {
        var copy = new FormatScheme
        {
            _name = _name,
            MaxStylesPerList = MaxStylesPerList,
        };
        copy._fills.Clear();
        copy._lines.Clear();
        copy._effects.Clear();
        copy._backgrounds.Clear();
        copy._fills.AddRange(_fills);
        copy._lines.AddRange(_lines);
        copy._effects.AddRange(_effects);
        copy._backgrounds.AddRange(_backgrounds);
        ThemeCloning.CopyPreserved(this, copy);
        return copy;
    }

    /// <summary>
    /// Removes every entry of the four lists without recording a change, so that a reader can fill the lists of a new scheme with the
    /// entries of a file, which may be fewer than three (FR-THM-061).
    /// </summary>
    internal void ClearStylesForRead()
    {
        _fills.Clear();
        _lines.Clear();
        _effects.Clear();
        _backgrounds.Clear();
    }

    /// <summary>
    /// Appends an entry read from a file to a list as a reader does while it builds the model: the change is not recorded and the list
    /// may stay below three entries.
    /// </summary>
    /// <param name="list">The list.</param>
    /// <param name="entry">The entry element.</param>
    /// <param name="reporter">The reporter of the load, which receives the limit diagnostic, or <see langword="null"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="entry"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="entry"/> is not an OOXML element payload, or <paramref name="list"/> is not defined.</exception>
    /// <exception cref="ResourceLimitExceededException">The list already holds the most entries it may.</exception>
    internal void AddLoadedStyle(FormatStyleList list, PreservedPayload entry, DiagnosticsReporter? reporter)
    {
        ValidateEntry(entry);
        List<PreservedPayload> target = List(list);
        ThemeEdits.EnsureRoom(this, LimitIds.MaxFormatStylesPerList, MaxStylesPerList, target.Count, reporter);
        target.Add(entry);
    }

    /// <summary>Gets the entry elements of a list, as the readers and writers of files use them.</summary>
    internal IReadOnlyList<PreservedPayload> Entries(FormatStyleList list)
    {
        return List(list);
    }

    /// <summary>Replaces the entry element at a position.</summary>
    internal void SetEntry(FormatStyleList list, int index, PreservedPayload entry)
    {
        SetEntry(List(list), index, entry);
    }

    /// <summary>Appends an entry element.</summary>
    internal void AddEntry(FormatStyleList list, PreservedPayload entry)
    {
        AddEntry(List(list), entry);
    }

    private List<PreservedPayload> List(FormatStyleList list)
    {
        return list switch
        {
            FormatStyleList.Fill => _fills,
            FormatStyleList.Line => _lines,
            FormatStyleList.Effect => _effects,
            FormatStyleList.BackgroundFill => _backgrounds,
            _ => throw new ArgumentException("The list is not a member of FormatStyleList.", nameof(list)),
        };
    }

    // The records of the entry at a position. They are read once, and again when the targets of the relationships changed.
    private FormatStyleEntry Read(FormatStyleList list, int index)
    {
        PreservedPayload payload = List(list)[index];
        _ = ThemeRelationshipTargets.TryGet(this, out ThemeTargetSet? targets);
        if (!_records.TryGetValue(payload, out FormatStyleEntry? entry) || !ReferenceEquals(entry.Targets, targets))
        {
            entry = FormatStyleSerializer.Read(this, list, payload);
            _records.AddOrUpdate(payload, entry);
        }

        return entry;
    }

    private void Replace(FormatStyleList list, int index, object value)
    {
        ArgumentNullException.ThrowIfNull(value);
        List<PreservedPayload> entries = List(list);
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, entries.Count);
        FormatStyleEntry previous = Read(list, index);
        if (!previous.Value.Equals(value))
        {
            PreservedPayload old = entries[index];
            PreservedPayload written = FormatStyleSerializer.Write(this, value, previous);
            SetEntry(entries, index, written);
            if (FormatStyleSerializer.LosesBranches(old, written))
            {
                ThemeRelationshipTargets.PresentationOf(this)?.EditDiagnostics?.Report(
                    DiagnosticDescriptors.AlternateContentFallbackDropped,
                    new DiagnosticLocation(),
                    deduplicationKey: "PS2112:a:fmtScheme");
            }
        }
    }

    private void Append(FormatStyleList list, object value)
    {
        ArgumentNullException.ThrowIfNull(value);
        ThemeEdits.EnsureRoom(this, LimitIds.MaxFormatStylesPerList, MaxStylesPerList, List(list).Count);
        AddEntry(List(list), FormatStyleSerializer.Write(this, value, null));
    }

    private static PreservedPayload DefaultLine(int width)
    {
        return ThemeXml.Entry(
            "ln",
            "<a:ln xmlns:a=\"" + ThemeXml.DrawingMlNamespace + "\" w=\"" + width.ToString(CultureInfo.InvariantCulture)
            + "\" cap=\"flat\" cmpd=\"sng\" algn=\"ctr\"><a:solidFill><a:schemeClr val=\"phClr\"/></a:solidFill><a:prstDash val=\"solid\"/></a:ln>");
    }

    private static PreservedPayload DefaultEffect()
    {
        return ThemeXml.Entry("effectStyle", "<a:effectStyle xmlns:a=\"" + ThemeXml.DrawingMlNamespace + "\"><a:effectLst/></a:effectStyle>");
    }

    private static void ValidateEntry(PreservedPayload entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        if (entry.IsBinary || entry.Format != PreservedFormat.Ooxml || entry.Kind != PreservedKind.Element)
        {
            throw new ArgumentException("A format scheme entry is the XML of an OOXML element, but this payload is " + entry + ".", nameof(entry));
        }
    }

    private void SetEntry(List<PreservedPayload> list, int index, PreservedPayload entry)
    {
        ValidateEntry(entry);
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, list.Count);
        if (ReferenceEquals(list[index], entry))
        {
            return;
        }

        ModelJournal.ListChanging(this, list);
        list[index] = entry;
        OnChanged(ChangeKind.Property);
        ThemeEdits.Note(this);
    }

    private void AddEntry(List<PreservedPayload> list, PreservedPayload entry)
    {
        ValidateEntry(entry);
        ThemeEdits.EnsureRoom(this, LimitIds.MaxFormatStylesPerList, MaxStylesPerList, list.Count);
        ModelJournal.ListChanging(this, list);
        list.Add(entry);
        OnChanged(ChangeKind.Property);
        ThemeEdits.Note(this);
    }

    private void RemoveEntryAt(List<PreservedPayload> list, int index, string listName)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, list.Count);
        if (list.Count <= 3)
        {
            throw new InvalidOperationException(
                "The " + listName + " style list of " + DiagnosticName + " has " + list.Count.ToString(CultureInfo.InvariantCulture)
                + " entries; a format scheme list keeps at least three (INV-THM-3), so none can be removed.");
        }

        ModelJournal.ListChanging(this, list);
        list.RemoveAt(index);
        OnChanged(ChangeKind.Property);
        ThemeEdits.Note(this);
    }
}

/// <summary>The four style lists of a <see cref="FormatScheme"/>, for the readers of files.</summary>
internal enum FormatStyleList
{
    /// <summary><c>a:fillStyleLst</c>.</summary>
    Fill,

    /// <summary><c>a:lnStyleLst</c>.</summary>
    Line,

    /// <summary><c>a:effectStyleLst</c>.</summary>
    Effect,

    /// <summary><c>a:bgFillStyleLst</c>.</summary>
    BackgroundFill,
}

/// <summary>
/// What a scheme keeps from reading its entries. A read of the deck fills it and nothing of the document is only here, so it is no part of the
/// state of the deck: a description or a dry run may fill it.
/// </summary>
internal sealed class FormatStyleEntryCache
{
    private readonly ConditionalWeakTable<PreservedPayload, FormatStyleEntry> _entries = new();

    /// <summary>Finds the records of a payload.</summary>
    /// <param name="payload">The payload.</param>
    /// <param name="entry">The records.</param>
    /// <returns><see langword="false"/> when it was not read.</returns>
    internal bool TryGetValue(PreservedPayload payload, [NotNullWhen(true)] out FormatStyleEntry? entry)
    {
        return _entries.TryGetValue(payload, out entry);
    }

    /// <summary>Keeps the records of a payload.</summary>
    /// <param name="payload">The payload.</param>
    /// <param name="entry">The records.</param>
    internal void AddOrUpdate(PreservedPayload payload, FormatStyleEntry entry)
    {
        _entries.AddOrUpdate(payload, entry);
    }
}

/// <summary>Constants and helpers for the theme types that hold DrawingML elements as preserved XML.</summary>
internal static class ThemeXml
{
    /// <summary>The DrawingML main namespace (<c>a:</c>).</summary>
    internal const string DrawingMlNamespace = "http://schemas.openxmlformats.org/drawingml/2006/main";

    /// <summary>Creates the payload of one DrawingML element with the prefix <c>a</c>.</summary>
    /// <param name="localName">The local name of the root element.</param>
    /// <param name="text">The element text, which declares the <c>a</c> prefix itself.</param>
    /// <returns>The payload.</returns>
    internal static PreservedPayload Entry(string localName, string text)
    {
        return PreservedPayload.CreateXml(
            PreservedFormat.Ooxml,
            PreservedKind.Element,
            PreservedAnchor.PartLevel,
            DrawingMlNamespace,
            localName,
            text,
            "a");
    }
}

// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;

namespace PowerSharp.Text.Fonts.OpenType.Layout;

/// <summary>The fields of the header of a GSUB or GPOS table (OpenType 1.9.1, "GSUB header" and "GPOS header"), as absolute positions.</summary>
/// <param name="MajorVersion">The major version, 1.</param>
/// <param name="MinorVersion">The minor version: 0, or 1 and later with feature variations.</param>
/// <param name="ScriptList">The position of the script list, or <see cref="LayoutData.None"/>.</param>
/// <param name="FeatureList">The position of the feature list, or <see cref="LayoutData.None"/>.</param>
/// <param name="LookupList">The position of the lookup list, or <see cref="LayoutData.None"/>.</param>
/// <param name="FeatureVariations">The position of the feature variations table (version 1.1), or <see cref="LayoutData.None"/>.</param>
internal readonly record struct LayoutHeader(int MajorVersion, int MinorVersion, long ScriptList, long FeatureList, long LookupList, long FeatureVariations);

/// <summary>What <see cref="OpenTypeLayoutTable.Validate"/> found.</summary>
/// <param name="ScriptCount">The number of script records.</param>
/// <param name="FeatureCount">The number of feature records.</param>
/// <param name="FeatureVariationCount">The number of feature variation records.</param>
/// <param name="LookupCount">The number of lookups in the lookup list.</param>
/// <param name="InvalidLookupCount">The number of lookups that were ignored.</param>
/// <param name="SubtableCount">The number of subtables of the valid lookups.</param>
/// <param name="InvalidSubtableCount">The number of those subtables that were ignored.</param>
internal readonly record struct LayoutValidationSummary(
    int ScriptCount,
    int FeatureCount,
    int FeatureVariationCount,
    int LookupCount,
    int InvalidLookupCount,
    int SubtableCount,
    int InvalidSubtableCount);

/// <summary>
/// The common part of GSUB and GPOS (OpenType 1.9.1, "OpenType Layout common table formats"; chapter 12 FR-LYT-019): the header, the
/// script, feature and lookup lists, feature variations (version 1.1) and extension lookups. Lookup subtables are parsed by the
/// derived table.
/// </summary>
/// <remarks>
/// <para>
/// Parsing is lazy. Loading the table reads the header and the lookup offsets; the script list, the feature list and the feature
/// variations are parsed on first use, and each lookup and each of its subtables when it is first asked for. What was parsed is kept,
/// so the table is immutable after construction from the caller's point of view and thread-safe.
/// </para>
/// <para>
/// Every offset is checked. A fault disables the smallest structure that holds it, with PS1202 (FR-LYT-024): a subtable whose
/// coverage lies outside the table is ignored, the rest of its lookup still applies. A wrong major version or a header that does
/// not fit disables the table. Extension subtables are resolved when the lookup is parsed; one that points at another extension
/// subtable, or whose type differs from the first extension subtable of its lookup, is ignored, so no chain of extensions is ever
/// followed. Contextual lookups name other lookups only by index; they are never followed while parsing.
/// </para>
/// </remarks>
internal abstract class OpenTypeLayoutTable
{
    private static readonly object s_invalid = new();

    private readonly LayoutHeader _header;
    private readonly object?[] _lookups;
    private readonly long _lookupOffsetsPosition;
    private ScriptList? _scripts;
    private FeatureList? _features;
    private FeatureVariations? _variations;

    /// <summary>Initializes the table from a parsed header.</summary>
    /// <param name="context">The table data and diagnostics.</param>
    /// <param name="header">The header.</param>
    protected OpenTypeLayoutTable(LayoutContext context, LayoutHeader header)
    {
        ArgumentNullException.ThrowIfNull(context);
        Context = context;
        _header = header;
        int lookupCount = ReadLookupCount(context, header.LookupList);
        _lookups = lookupCount == 0 ? [] : new object?[lookupCount];
        _lookupOffsetsPosition = header.LookupList + 2;
    }

    /// <summary>Gets the table data and diagnostics.</summary>
    public LayoutContext Context { get; }

    /// <summary>Gets the major version, 1.</summary>
    public int MajorVersion => _header.MajorVersion;

    /// <summary>Gets the minor version.</summary>
    public int MinorVersion => _header.MinorVersion;

    /// <summary>Gets the lookup type of extension subtables: 7 in GSUB, 9 in GPOS.</summary>
    public abstract int ExtensionLookupType { get; }

    /// <summary>Gets the highest lookup type the table defines.</summary>
    public abstract int MaxLookupType { get; }

    /// <summary>Gets the script list, parsed on first use; empty when the table has none or it is invalid.</summary>
    public ScriptList Scripts
    {
        get
        {
            ScriptList? scripts = Volatile.Read(ref _scripts);
            if (scripts is null)
            {
                scripts = ScriptList.Parse(Context, _header.ScriptList, Features.Count);
                scripts = Interlocked.CompareExchange(ref _scripts, scripts, null) ?? scripts;
            }

            return scripts;
        }
    }

    /// <summary>Gets the feature list, parsed on first use; empty when the table has none or it is invalid.</summary>
    public FeatureList Features
    {
        get
        {
            FeatureList? features = Volatile.Read(ref _features);
            if (features is null)
            {
                features = FeatureList.Parse(Context, _header.FeatureList, LookupCount);
                features = Interlocked.CompareExchange(ref _features, features, null) ?? features;
            }

            return features;
        }
    }

    /// <summary>Gets the feature variations (version 1.1), parsed on first use; empty when the table has none or they are invalid.</summary>
    public FeatureVariations FeatureVariations
    {
        get
        {
            FeatureVariations? variations = Volatile.Read(ref _variations);
            if (variations is null)
            {
                variations = FeatureVariations.Parse(Context, _header.FeatureVariations, Features.Count, LookupCount);
                variations = Interlocked.CompareExchange(ref _variations, variations, null) ?? variations;
            }

            return variations;
        }
    }

    /// <summary>Gets the number of lookups of the lookup list (valid or not).</summary>
    public int LookupCount => _lookups.Length;

    /// <summary>Gets a lookup, parsing it on first use.</summary>
    /// <param name="index">The index in the lookup list.</param>
    /// <returns>The lookup, or <see langword="null"/> when the index is out of range or the lookup is invalid (PS1202 reported once).</returns>
    public LayoutLookup? GetLookup(int index)
    {
        if (index < 0 || index >= _lookups.Length)
        {
            return null;
        }

        object? slot = Volatile.Read(ref _lookups[index]);
        if (slot is null)
        {
            long position = LayoutData.Offset16(Context.Span, _header.LookupList, _lookupOffsetsPosition + (index * 2L));
            slot = (object?)LayoutLookup.Parse(this, index, position) ?? s_invalid;
            slot = Interlocked.CompareExchange(ref _lookups[index], slot, null) ?? slot;
        }

        return slot as LayoutLookup;
    }

    /// <summary>Parses every structure of the table now and counts what is invalid; faults are reported as they are found.</summary>
    /// <returns>The counts.</returns>
    public LayoutValidationSummary Validate()
    {
        ScriptList scripts = Scripts;
        FeatureList features = Features;
        FeatureVariations variations = FeatureVariations;
        int invalidLookups = 0;
        int subtables = 0;
        int invalidSubtables = 0;
        for (int i = 0; i < LookupCount; i++)
        {
            LayoutLookup? lookup = GetLookup(i);
            if (lookup is null)
            {
                invalidLookups++;
                continue;
            }

            subtables += lookup.SubtableCount;
            for (int s = 0; s < lookup.SubtableCount; s++)
            {
                if (lookup.GetSubtable(s) is null)
                {
                    invalidSubtables++;
                }
            }
        }

        return new LayoutValidationSummary(scripts.Count, features.Count, variations.Count, LookupCount, invalidLookups, subtables, invalidSubtables);
    }

    /// <summary>Parses one lookup subtable of a known (non-extension) type.</summary>
    /// <param name="lookupType">The lookup type, 1 to <see cref="MaxLookupType"/>, never <see cref="ExtensionLookupType"/>.</param>
    /// <param name="position">The position of the subtable; at least its first two bytes are inside the table.</param>
    /// <param name="path">The path for diagnostics.</param>
    /// <returns>The subtable, or <see langword="null"/> when it is invalid (PS1202 reported).</returns>
    internal abstract LookupSubtable? ParseSubtable(int lookupType, int position, string path);

    /// <summary>Parses the header of a GSUB or GPOS table.</summary>
    /// <param name="context">The table.</param>
    /// <param name="header">The header.</param>
    /// <returns><see langword="true"/> when the table is usable; otherwise PS1202 was reported and the table must be ignored.</returns>
    protected static bool TryParseHeader(LayoutContext context, out LayoutHeader header)
    {
        ArgumentNullException.ThrowIfNull(context);
        ReadOnlySpan<byte> data = context.Span;
        header = default;
        if (!LayoutData.Fits(data, 0, 10))
        {
            context.Fault(0, string.Empty, "The table is shorter than its header; it is ignored.");
            return false;
        }

        int major = LayoutData.U16(data, 0);
        int minor = LayoutData.U16(data, 2);
        if (major != 1)
        {
            context.Fault(0, string.Empty, "The major version " + major.ToString(CultureInfo.InvariantCulture) + " is not supported; the table is ignored.");
            return false;
        }

        long variations = LayoutData.None;
        if (minor >= 1)
        {
            if (LayoutData.Fits(data, 0, 14))
            {
                variations = LayoutData.Offset32(data, 0, 10);
            }
            else
            {
                context.Fault(0, string.Empty, "The version 1.1 header is truncated; feature variations are ignored.");
            }
        }

        header = new LayoutHeader(
            major,
            minor,
            CheckListOffset(context, LayoutData.Offset16(data, 0, 4), "ScriptList"),
            CheckListOffset(context, LayoutData.Offset16(data, 0, 6), "FeatureList"),
            CheckListOffset(context, LayoutData.Offset16(data, 0, 8), "LookupList"),
            CheckListOffset(context, variations, "FeatureVariations"));
        return true;
    }

    private static long CheckListOffset(LayoutContext context, long position, string name)
    {
        if (position == LayoutData.None || LayoutData.Fits(context.Span, position, 2))
        {
            return position;
        }

        context.Fault(position, name, "The offset points outside the table; the structure is treated as empty.");
        return LayoutData.None;
    }

    private static int ReadLookupCount(LayoutContext context, long position)
    {
        if (position == LayoutData.None)
        {
            return 0;
        }

        int count = LayoutData.U16(context.Span, position);
        if (!LayoutData.Fits(context.Span, position + 2, count * 2L))
        {
            context.Fault(position, "LookupList", "The lookup offsets are truncated; the lookup list is treated as empty.");
            return 0;
        }

        return count;
    }
}

/// <summary>A lookup table (OpenType 1.9.1, "Lookup table"), with its extension subtables resolved; subtables are parsed on first use.</summary>
internal sealed class LayoutLookup
{
    private static readonly object s_invalid = new();

    private readonly OpenTypeLayoutTable _table;
    private readonly int[] _targets;
    private readonly object?[] _subtables;
    private readonly string _path;

    private LayoutLookup(OpenTypeLayoutTable table, int index, int position, int lookupType, bool isExtension, LayoutLookupFlags flags, int markFilteringSet, int[] targets, string path)
    {
        _table = table;
        Index = index;
        Position = position;
        LookupType = lookupType;
        IsExtension = isExtension;
        Flags = flags;
        MarkFilteringSet = markFilteringSet;
        _targets = targets;
        _subtables = targets.Length == 0 ? [] : new object?[targets.Length];
        _path = path;
    }

    /// <summary>Gets the index of the lookup in the lookup list.</summary>
    public int Index { get; }

    /// <summary>Gets the position of the lookup table.</summary>
    public int Position { get; }

    /// <summary>Gets the lookup type; for an extension lookup, the type of its subtables (the extension type itself when none is usable).</summary>
    public int LookupType { get; }

    /// <summary>Gets a value indicating whether the lookup is made of extension subtables.</summary>
    public bool IsExtension { get; }

    /// <summary>Gets the lookup flags.</summary>
    public LayoutLookupFlags Flags { get; }

    /// <summary>Gets the mark attachment class filter (the high byte of the flags); 0 for none.</summary>
    public int MarkAttachmentClass => (int)(Flags & LayoutLookupFlags.MarkAttachmentClassMask) >> 8;

    /// <summary>Gets the index of the mark glyph set of GDEF that filters marks, or -1 when <see cref="LayoutLookupFlags.UseMarkFilteringSet"/> is not set.</summary>
    public int MarkFilteringSet { get; }

    /// <summary>Gets the number of subtables (valid or not).</summary>
    public int SubtableCount => _targets.Length;

    /// <summary>Gets a subtable, parsing it on first use.</summary>
    /// <param name="index">The index of the subtable.</param>
    /// <returns>The subtable, or <see langword="null"/> when the index is out of range or the subtable is invalid (PS1202 reported once).</returns>
    public LookupSubtable? GetSubtable(int index)
    {
        if (index < 0 || index >= _targets.Length || _targets[index] < 0)
        {
            return null;
        }

        object? slot = Volatile.Read(ref _subtables[index]);
        if (slot is null)
        {
            string path = _path + "/" + LayoutData.Indexed("Subtable", index);
            slot = _table.Context.Charge(1, _targets[index], path)
                ? (object?)_table.ParseSubtable(LookupType, _targets[index], path) ?? s_invalid
                : s_invalid;
            slot = Interlocked.CompareExchange(ref _subtables[index], slot, null) ?? slot;
        }

        return slot as LookupSubtable;
    }

    /// <summary>Parses a lookup table and resolves its extension subtables.</summary>
    /// <param name="table">The GSUB or GPOS table.</param>
    /// <param name="index">The index in the lookup list.</param>
    /// <param name="position">The position, or <see cref="LayoutData.None"/> for a null offset.</param>
    /// <returns>The lookup, or <see langword="null"/> when it is invalid (PS1202 reported).</returns>
    internal static LayoutLookup? Parse(OpenTypeLayoutTable table, int index, long position)
    {
        LayoutContext context = table.Context;
        ReadOnlySpan<byte> data = context.Span;
        string path = "LookupList/" + LayoutData.Indexed("Lookup", index);
        if (position == LayoutData.None || !LayoutData.Fits(data, position, 6))
        {
            context.Fault(position, path, "The lookup is missing or lies outside the table; it is ignored.");
            return null;
        }

        int lookupType = LayoutData.U16(data, position);
        var flags = (LayoutLookupFlags)LayoutData.U16(data, position + 2);
        int count = LayoutData.U16(data, position + 4);
        bool filtered = (flags & LayoutLookupFlags.UseMarkFilteringSet) != 0;
        if (!LayoutData.Fits(data, position + 6, (count * 2L) + (filtered ? 2 : 0)))
        {
            context.Fault(position, path, "The subtable offsets of the lookup are truncated; the lookup is ignored.");
            return null;
        }

        if (lookupType < 1 || lookupType > table.MaxLookupType)
        {
            context.Fault(position, path, "The lookup type " + lookupType.ToString(CultureInfo.InvariantCulture) + " is unknown; the lookup is ignored.");
            return null;
        }

        if (!context.Charge(count, position, path))
        {
            return null;
        }

        int markFilteringSet = filtered ? LayoutData.U16(data, position + 6 + (count * 2L)) : -1;
        bool isExtension = lookupType == table.ExtensionLookupType;
        int[] targets = count == 0 ? [] : new int[count];
        int resolvedType = isExtension ? 0 : lookupType;
        for (int i = 0; i < count; i++)
        {
            long target = LayoutData.Offset16(data, position, position + 6 + (i * 2L));
            string subtablePath = path + "/" + LayoutData.Indexed("Subtable", i);
            if (isExtension)
            {
                target = ResolveExtension(table, target, ref resolvedType, subtablePath);
            }
            else if (target == LayoutData.None || !LayoutData.Fits(data, target, 2))
            {
                context.Fault(position, subtablePath, "The subtable offset is null or points outside the table; the subtable is ignored.");
                target = LayoutData.None;
            }

            targets[i] = (int)target;
        }

        return new LayoutLookup(table, index, (int)position, resolvedType == 0 ? lookupType : resolvedType, isExtension, flags, markFilteringSet, targets, path);
    }

    private static long ResolveExtension(OpenTypeLayoutTable table, long extension, ref int resolvedType, string path)
    {
        LayoutContext context = table.Context;
        ReadOnlySpan<byte> data = context.Span;
        if (extension == LayoutData.None || !LayoutData.Fits(data, extension, 8))
        {
            context.Fault(extension, path, "The extension subtable is missing or lies outside the table; it is ignored.");
            return LayoutData.None;
        }

        int format = LayoutData.U16(data, extension);
        int extensionType = LayoutData.U16(data, extension + 2);
        if (format != 1)
        {
            context.Fault(extension, path, "The extension subtable format " + format.ToString(CultureInfo.InvariantCulture) + " is unknown; it is ignored.");
            return LayoutData.None;
        }

        if (extensionType == table.ExtensionLookupType || extensionType < 1 || extensionType > table.MaxLookupType)
        {
            context.Fault(extension, path, "The extension subtable refers to lookup type " + extensionType.ToString(CultureInfo.InvariantCulture) + ", which an extension cannot hold; it is ignored.");
            return LayoutData.None;
        }

        if (resolvedType != 0 && extensionType != resolvedType)
        {
            context.Fault(extension, path, "The extension subtable has another lookup type than the first subtable of its lookup; it is ignored.");
            return LayoutData.None;
        }

        long target = LayoutData.Offset32(data, extension, extension + 4);
        if (target == LayoutData.None || !LayoutData.Fits(data, target, 2))
        {
            context.Fault(extension, path, "The extension offset is null or points outside the table; the subtable is ignored.");
            return LayoutData.None;
        }

        resolvedType = extensionType;
        return target;
    }
}

/// <summary>A language system table (OpenType 1.9.1, "Language system table"): the features of a script and language.</summary>
internal sealed class LangSysTable
{
    private readonly ushort[] _featureIndices;

    private LangSysTable(int requiredFeatureIndex, ushort[] featureIndices)
    {
        RequiredFeatureIndex = requiredFeatureIndex;
        _featureIndices = featureIndices;
    }

    /// <summary>Gets the index of the required feature, or -1 when there is none.</summary>
    public int RequiredFeatureIndex { get; }

    /// <summary>Gets the indexes of the features in the feature list; indexes beyond the list were dropped.</summary>
    public IReadOnlyList<ushort> FeatureIndices => _featureIndices;

    /// <summary>Parses a language system table.</summary>
    /// <param name="context">The table.</param>
    /// <param name="position">The position.</param>
    /// <param name="featureCount">The number of features, to check indexes.</param>
    /// <param name="path">The path for diagnostics.</param>
    /// <returns>The table, or <see langword="null"/> when it is invalid (PS1202 reported).</returns>
    internal static LangSysTable? Parse(LayoutContext context, long position, int featureCount, string path)
    {
        ReadOnlySpan<byte> data = context.Span;
        if (!LayoutData.Fits(data, position, 6) || !LayoutData.Fits(data, position + 6, LayoutData.U16(data, position + 4) * 2L))
        {
            context.Fault(position, path, "The language system table lies outside the table or is truncated; it is ignored.");
            return null;
        }

        int count = LayoutData.U16(data, position + 4);
        if (!context.Charge(count, position, path))
        {
            return null;
        }

        int required = LayoutData.U16(data, position + 2);
        if (required == 0xFFFF)
        {
            required = -1;
        }
        else if (required >= featureCount)
        {
            context.Fault(position, path, "The required feature index is beyond the feature list; there is no required feature.");
            required = -1;
        }

        var indices = new List<ushort>(count);
        bool dropped = false;
        for (int i = 0; i < count; i++)
        {
            ushort featureIndex = LayoutData.U16(data, position + 6 + (i * 2L));
            if (featureIndex < featureCount)
            {
                indices.Add(featureIndex);
            }
            else
            {
                dropped = true;
            }
        }

        if (dropped)
        {
            context.Fault(position, path, "Some feature indexes are beyond the feature list; they are dropped.");
        }

        return new LangSysTable(required, [.. indices]);
    }
}

/// <summary>A script table (OpenType 1.9.1, "Script table"): the default language system and the language systems of a script.</summary>
internal sealed class ScriptTable
{
    private readonly uint[] _languageTags;
    private readonly LangSysTable?[] _languages;

    private ScriptTable(LangSysTable? defaultLanguage, uint[] languageTags, LangSysTable?[] languages)
    {
        DefaultLanguage = defaultLanguage;
        _languageTags = languageTags;
        _languages = languages;
    }

    /// <summary>Gets the default language system, or <see langword="null"/> when there is none or it is invalid.</summary>
    public LangSysTable? DefaultLanguage { get; }

    /// <summary>Gets the number of language system records.</summary>
    public int LanguageCount => _languageTags.Length;

    /// <summary>Gets the tag of a language system record.</summary>
    /// <param name="index">The index.</param>
    /// <returns>The tag.</returns>
    public uint GetLanguageTag(int index)
    {
        return _languageTags[index];
    }

    /// <summary>Gets the language system of a record.</summary>
    /// <param name="index">The index.</param>
    /// <returns>The language system, or <see langword="null"/> when it is invalid.</returns>
    public LangSysTable? GetLanguage(int index)
    {
        return _languages[index];
    }

    /// <summary>Finds the language system of a tag (the first record of the tag).</summary>
    /// <param name="tag">The language system tag.</param>
    /// <returns>The language system, or <see langword="null"/> when there is none.</returns>
    public LangSysTable? FindLanguage(uint tag)
    {
        int index = Array.IndexOf(_languageTags, tag);
        return index >= 0 ? _languages[index] : null;
    }

    /// <summary>Parses a script table.</summary>
    /// <param name="context">The table.</param>
    /// <param name="position">The position.</param>
    /// <param name="featureCount">The number of features, to check indexes.</param>
    /// <param name="cache">The language systems already parsed, by position, so that shared tables are parsed once.</param>
    /// <param name="path">The path for diagnostics.</param>
    /// <returns>The table, or <see langword="null"/> when it is invalid (PS1202 reported).</returns>
    internal static ScriptTable? Parse(LayoutContext context, long position, int featureCount, Dictionary<long, LangSysTable?> cache, string path)
    {
        ReadOnlySpan<byte> data = context.Span;
        if (!LayoutData.Fits(data, position, 4) || !LayoutData.Fits(data, position + 4, LayoutData.U16(data, position + 2) * 6L))
        {
            context.Fault(position, path, "The script table lies outside the table or is truncated; it is ignored.");
            return null;
        }

        int count = LayoutData.U16(data, position + 2);
        if (!context.Charge(count, position, path))
        {
            return null;
        }

        long defaultPosition = LayoutData.Offset16(data, position, position);
        LangSysTable? defaultLanguage = defaultPosition == LayoutData.None ? null : ParseCached(context, defaultPosition, featureCount, cache, path + "/DefaultLangSys");
        uint[] tags = count == 0 ? [] : new uint[count];
        LangSysTable?[] languages = count == 0 ? [] : new LangSysTable?[count];
        for (int i = 0; i < count; i++)
        {
            long record = position + 4 + (i * 6L);
            tags[i] = LayoutData.U32(data, record);
            string languagePath = path + "/" + LayoutData.Indexed("LangSys", i);
            long languagePosition = LayoutData.Offset16(data, position, record + 4);
            if (languagePosition == LayoutData.None)
            {
                context.Fault(record, languagePath, "The language system offset is null; the record is ignored.");
                continue;
            }

            languages[i] = ParseCached(context, languagePosition, featureCount, cache, languagePath);
        }

        return new ScriptTable(defaultLanguage, tags, languages);
    }

    private static LangSysTable? ParseCached(LayoutContext context, long position, int featureCount, Dictionary<long, LangSysTable?> cache, string path)
    {
        if (!cache.TryGetValue(position, out LangSysTable? table))
        {
            table = LangSysTable.Parse(context, position, featureCount, path);
            cache[position] = table;
        }

        return table;
    }
}

/// <summary>A script list (OpenType 1.9.1, "Script list table"), parsed as a whole on first use.</summary>
internal sealed class ScriptList
{
    private readonly uint[] _tags;
    private readonly ScriptTable?[] _scripts;

    private ScriptList(uint[] tags, ScriptTable?[] scripts)
    {
        _tags = tags;
        _scripts = scripts;
    }

    /// <summary>Gets the empty list.</summary>
    public static ScriptList Empty { get; } = new([], []);

    /// <summary>Gets the number of script records.</summary>
    public int Count => _tags.Length;

    /// <summary>Gets the tag of a script record.</summary>
    /// <param name="index">The index.</param>
    /// <returns>The script tag.</returns>
    public uint GetTag(int index)
    {
        return _tags[index];
    }

    /// <summary>Gets the script table of a record.</summary>
    /// <param name="index">The index.</param>
    /// <returns>The script, or <see langword="null"/> when it is invalid.</returns>
    public ScriptTable? GetScript(int index)
    {
        return _scripts[index];
    }

    /// <summary>Finds the script table of a tag (the first record of the tag).</summary>
    /// <param name="tag">The script tag, such as <c>latn</c> or <c>DFLT</c>.</param>
    /// <returns>The script, or <see langword="null"/> when there is none.</returns>
    public ScriptTable? Find(uint tag)
    {
        int index = Array.IndexOf(_tags, tag);
        return index >= 0 ? _scripts[index] : null;
    }

    /// <summary>Parses a script list.</summary>
    /// <param name="context">The table.</param>
    /// <param name="position">The position, or <see cref="LayoutData.None"/>.</param>
    /// <param name="featureCount">The number of features, to check indexes.</param>
    /// <returns>The list; <see cref="Empty"/> when there is none or it is invalid (PS1202 reported).</returns>
    internal static ScriptList Parse(LayoutContext context, long position, int featureCount)
    {
        const string Path = "ScriptList";
        if (position == LayoutData.None)
        {
            return Empty;
        }

        ReadOnlySpan<byte> data = context.Span;
        int count = LayoutData.U16(data, position);
        if (!LayoutData.Fits(data, position + 2, count * 6L))
        {
            context.Fault(position, Path, "The script records are truncated; the script list is treated as empty.");
            return Empty;
        }

        if (!context.Charge(count, position, Path))
        {
            return Empty;
        }

        uint[] tags = new uint[count];
        var scripts = new ScriptTable?[count];
        var scriptCache = new Dictionary<long, ScriptTable?>();
        var languageCache = new Dictionary<long, LangSysTable?>();
        for (int i = 0; i < count; i++)
        {
            long record = position + 2 + (i * 6L);
            tags[i] = LayoutData.U32(data, record);
            string path = Path + "/" + LayoutData.Indexed("Script", i);
            long scriptPosition = LayoutData.Offset16(data, position, record + 4);
            if (scriptPosition == LayoutData.None)
            {
                context.Fault(record, path, "The script offset is null; the record is ignored.");
                continue;
            }

            if (!scriptCache.TryGetValue(scriptPosition, out ScriptTable? script))
            {
                script = ScriptTable.Parse(context, scriptPosition, featureCount, languageCache, path);
                scriptCache[scriptPosition] = script;
            }

            scripts[i] = script;
        }

        return new ScriptList(tags, scripts);
    }
}

/// <summary>The parameters of a <c>size</c> feature (OpenType feature registry, <c>size</c>).</summary>
/// <param name="DesignSize">The design size in decipoints.</param>
/// <param name="SubfamilyId">The identifier of the size range group; 0 when only the design size is given.</param>
/// <param name="SubfamilyNameId">The <c>name</c> ID of the subfamily, or 0.</param>
/// <param name="RangeStart">The small end of the recommended size range in decipoints (exclusive).</param>
/// <param name="RangeEnd">The large end of the recommended size range in decipoints (inclusive).</param>
internal readonly record struct SizeFeatureParameters(ushort DesignSize, ushort SubfamilyId, ushort SubfamilyNameId, ushort RangeStart, ushort RangeEnd);

/// <summary>The parameters of a character variant feature <c>cv01</c> to <c>cv99</c> (OpenType feature registry).</summary>
/// <param name="LabelNameId">The <c>name</c> ID of the feature label, or 0.</param>
/// <param name="TooltipNameId">The <c>name</c> ID of the tooltip, or 0.</param>
/// <param name="SampleTextNameId">The <c>name</c> ID of the sample text, or 0.</param>
/// <param name="NamedParameterCount">The number of named parameters.</param>
/// <param name="FirstParameterLabelNameId">The <c>name</c> ID of the first named parameter label, or 0.</param>
/// <param name="Characters">The Unicode scalar values the feature applies to.</param>
internal sealed record CharacterVariantParameters(
    ushort LabelNameId,
    ushort TooltipNameId,
    ushort SampleTextNameId,
    ushort NamedParameterCount,
    ushort FirstParameterLabelNameId,
    IReadOnlyList<int> Characters);

/// <summary>A feature table (OpenType 1.9.1, "Feature table"): the lookups of a feature and the position of its parameters.</summary>
internal sealed class FeatureTable
{
    private readonly ReadOnlyMemory<byte> _data;
    private readonly ushort[] _lookupIndices;
    private readonly long _featureListPosition;

    private FeatureTable(ReadOnlyMemory<byte> data, long position, long parametersPosition, long featureListPosition, ushort[] lookupIndices)
    {
        _data = data;
        Position = position;
        ParametersPosition = parametersPosition;
        _featureListPosition = featureListPosition;
        _lookupIndices = lookupIndices;
    }

    /// <summary>Gets the position of the feature table.</summary>
    public long Position { get; }

    /// <summary>Gets the position of the feature parameters, or <see cref="LayoutData.None"/>.</summary>
    public long ParametersPosition { get; }

    /// <summary>Gets the indexes of the lookups of the feature, in order; indexes beyond the lookup list were dropped.</summary>
    public IReadOnlyList<ushort> LookupIndices => _lookupIndices;

    /// <summary>
    /// Reads the parameters of a <c>size</c> feature. Old fonts count the offset from the feature list instead of the feature table;
    /// that position is tried when the specified one does not hold valid parameters, as the registry recommends.
    /// </summary>
    /// <param name="parameters">The parameters.</param>
    /// <returns><see langword="true"/> when valid parameters were found.</returns>
    public bool TryGetSizeParameters(out SizeFeatureParameters parameters)
    {
        if (ParametersPosition != LayoutData.None && TryReadSize(ParametersPosition, out parameters))
        {
            return true;
        }

        if (ParametersPosition != LayoutData.None && _featureListPosition != LayoutData.None)
        {
            long legacy = _featureListPosition + (ParametersPosition - Position);
            if (TryReadSize(legacy, out parameters))
            {
                return true;
            }
        }

        parameters = default;
        return false;
    }

    /// <summary>Reads the parameters of a stylistic set feature <c>ss01</c> to <c>ss20</c>.</summary>
    /// <param name="uiNameId">The <c>name</c> ID of the user-interface string of the set.</param>
    /// <returns><see langword="true"/> when the parameters are present and of version 0.</returns>
    public bool TryGetStylisticSetParameters(out ushort uiNameId)
    {
        ReadOnlySpan<byte> data = _data.Span;
        if (ParametersPosition != LayoutData.None && LayoutData.Fits(data, ParametersPosition, 4) && LayoutData.U16(data, ParametersPosition) == 0)
        {
            uiNameId = LayoutData.U16(data, ParametersPosition + 2);
            return true;
        }

        uiNameId = 0;
        return false;
    }

    /// <summary>Reads the parameters of a character variant feature <c>cv01</c> to <c>cv99</c>.</summary>
    /// <param name="parameters">The parameters, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when the parameters are present, of format 0 and complete.</returns>
    public bool TryGetCharacterVariantParameters(out CharacterVariantParameters? parameters)
    {
        parameters = null;
        ReadOnlySpan<byte> data = _data.Span;
        long position = ParametersPosition;
        if (position == LayoutData.None || !LayoutData.Fits(data, position, 14) || LayoutData.U16(data, position) != 0)
        {
            return false;
        }

        int count = LayoutData.U16(data, position + 12);
        if (!LayoutData.Fits(data, position + 14, count * 3L))
        {
            return false;
        }

        int[] characters = new int[count];
        for (int i = 0; i < count; i++)
        {
            long at = position + 14 + (i * 3L);
            characters[i] = (data[(int)at] << 16) | (data[(int)at + 1] << 8) | data[(int)at + 2];
        }

        parameters = new CharacterVariantParameters(
            LayoutData.U16(data, position + 2),
            LayoutData.U16(data, position + 4),
            LayoutData.U16(data, position + 6),
            LayoutData.U16(data, position + 8),
            LayoutData.U16(data, position + 10),
            characters);
        return true;
    }

    /// <summary>Parses a feature table.</summary>
    /// <param name="context">The table.</param>
    /// <param name="position">The position.</param>
    /// <param name="featureListPosition">The position of the feature list (for the legacy <c>size</c> offset), or <see cref="LayoutData.None"/>.</param>
    /// <param name="lookupCount">The number of lookups, to check indexes.</param>
    /// <param name="path">The path for diagnostics.</param>
    /// <returns>The feature, or <see langword="null"/> when it is invalid (PS1202 reported).</returns>
    internal static FeatureTable? Parse(LayoutContext context, long position, long featureListPosition, int lookupCount, string path)
    {
        ReadOnlySpan<byte> data = context.Span;
        if (!LayoutData.Fits(data, position, 4) || !LayoutData.Fits(data, position + 4, LayoutData.U16(data, position + 2) * 2L))
        {
            context.Fault(position, path, "The feature table lies outside the table or is truncated; it is ignored.");
            return null;
        }

        int count = LayoutData.U16(data, position + 2);
        if (!context.Charge(count, position, path))
        {
            return null;
        }

        long parameters = LayoutData.Offset16(data, position, position);
        if (parameters != LayoutData.None && !LayoutData.Fits(data, parameters, 2))
        {
            context.Fault(position, path, "The feature parameters lie outside the table; they are ignored.");
            parameters = LayoutData.None;
        }

        var indices = new List<ushort>(count);
        for (int i = 0; i < count; i++)
        {
            ushort lookupIndex = LayoutData.U16(data, position + 4 + (i * 2L));
            if (lookupIndex < lookupCount)
            {
                indices.Add(lookupIndex);
            }
        }

        if (indices.Count != count)
        {
            context.Fault(position, path, "Some lookup indexes are beyond the lookup list; they are dropped.");
        }

        return new FeatureTable(context.Data, position, parameters, featureListPosition, [.. indices]);
    }

    private bool TryReadSize(long position, out SizeFeatureParameters parameters)
    {
        ReadOnlySpan<byte> data = _data.Span;
        parameters = default;
        if (!LayoutData.Fits(data, position, 10))
        {
            return false;
        }

        var candidate = new SizeFeatureParameters(
            LayoutData.U16(data, position),
            LayoutData.U16(data, position + 2),
            LayoutData.U16(data, position + 4),
            LayoutData.U16(data, position + 6),
            LayoutData.U16(data, position + 8));
        bool designOnly = candidate.SubfamilyId == 0 && candidate.SubfamilyNameId == 0 && candidate.RangeStart == 0 && candidate.RangeEnd == 0;
        bool ranged = candidate.DesignSize >= candidate.RangeStart && candidate.DesignSize <= candidate.RangeEnd
            && candidate.SubfamilyNameId is >= 256 and <= 32767;
        if (candidate.DesignSize == 0 || !(designOnly || ranged))
        {
            return false;
        }

        parameters = candidate;
        return true;
    }
}

/// <summary>A feature list (OpenType 1.9.1, "Feature list table"), parsed as a whole on first use.</summary>
internal sealed class FeatureList
{
    private readonly uint[] _tags;
    private readonly FeatureTable?[] _features;

    private FeatureList(uint[] tags, FeatureTable?[] features)
    {
        _tags = tags;
        _features = features;
    }

    /// <summary>Gets the empty list.</summary>
    public static FeatureList Empty { get; } = new([], []);

    /// <summary>Gets the number of feature records.</summary>
    public int Count => _tags.Length;

    /// <summary>Gets the tag of a feature record.</summary>
    /// <param name="index">The index.</param>
    /// <returns>The feature tag.</returns>
    public uint GetTag(int index)
    {
        return _tags[index];
    }

    /// <summary>Gets the feature table of a record.</summary>
    /// <param name="index">The index.</param>
    /// <returns>The feature, or <see langword="null"/> when it is invalid.</returns>
    public FeatureTable? GetFeature(int index)
    {
        return _features[index];
    }

    /// <summary>Parses a feature list.</summary>
    /// <param name="context">The table.</param>
    /// <param name="position">The position, or <see cref="LayoutData.None"/>.</param>
    /// <param name="lookupCount">The number of lookups, to check indexes.</param>
    /// <returns>The list; <see cref="Empty"/> when there is none or it is invalid (PS1202 reported).</returns>
    internal static FeatureList Parse(LayoutContext context, long position, int lookupCount)
    {
        const string Path = "FeatureList";
        if (position == LayoutData.None)
        {
            return Empty;
        }

        ReadOnlySpan<byte> data = context.Span;
        int count = LayoutData.U16(data, position);
        if (!LayoutData.Fits(data, position + 2, count * 6L))
        {
            context.Fault(position, Path, "The feature records are truncated; the feature list is treated as empty.");
            return Empty;
        }

        if (!context.Charge(count, position, Path))
        {
            return Empty;
        }

        uint[] tags = new uint[count];
        var features = new FeatureTable?[count];
        var cache = new Dictionary<long, FeatureTable?>();
        for (int i = 0; i < count; i++)
        {
            long record = position + 2 + (i * 6L);
            tags[i] = LayoutData.U32(data, record);
            string path = Path + "/" + LayoutData.Indexed("Feature", i);
            long featurePosition = LayoutData.Offset16(data, position, record + 4);
            if (featurePosition == LayoutData.None)
            {
                context.Fault(record, path, "The feature offset is null; the record is ignored.");
                continue;
            }

            if (!cache.TryGetValue(featurePosition, out FeatureTable? feature))
            {
                feature = FeatureTable.Parse(context, featurePosition, position, lookupCount, path);
                cache[featurePosition] = feature;
            }

            features[i] = feature;
        }

        return new FeatureList(tags, features);
    }
}

/// <summary>A condition of a condition set (OpenType 1.9.1, "Condition table"): format 1 tests the range of one axis.</summary>
/// <param name="Format">The format; only format 1 is defined, any other makes its condition set never match.</param>
/// <param name="AxisIndex">The index of the axis in <c>fvar</c>.</param>
/// <param name="MinValue">The smallest normalized coordinate, F2DOT14.</param>
/// <param name="MaxValue">The largest normalized coordinate, F2DOT14.</param>
internal readonly record struct FeatureCondition(int Format, ushort AxisIndex, short MinValue, short MaxValue)
{
    /// <summary>Tells whether normalized coordinates meet the condition; a missing coordinate is 0 (the default instance).</summary>
    /// <param name="coordinates">The normalized coordinates in F2DOT14, one per axis of <c>fvar</c>.</param>
    /// <returns><see langword="true"/> when the condition holds.</returns>
    public bool Matches(ReadOnlySpan<short> coordinates)
    {
        if (Format != 1)
        {
            return false;
        }

        short value = AxisIndex < coordinates.Length ? coordinates[AxisIndex] : (short)0;
        return value >= MinValue && value <= MaxValue;
    }
}

/// <summary>One substitution of a feature table substitution table: the feature at <see cref="FeatureIndex"/> is replaced by <see cref="Feature"/>.</summary>
/// <param name="FeatureIndex">The index of the feature in the feature list.</param>
/// <param name="Feature">The alternate feature table.</param>
internal sealed record FeatureSubstitution(ushort FeatureIndex, FeatureTable Feature);

/// <summary>One feature variation record: a condition set and the feature substitutions that apply when it matches.</summary>
internal sealed class FeatureVariationRecord
{
    /// <summary>Initializes a record.</summary>
    /// <param name="conditions">The conditions, all of which must hold; empty for the universal condition set.</param>
    /// <param name="substitutions">The substitutions, in increasing feature index order as stored.</param>
    public FeatureVariationRecord(IReadOnlyList<FeatureCondition> conditions, IReadOnlyList<FeatureSubstitution> substitutions)
    {
        Conditions = conditions;
        Substitutions = substitutions;
    }

    /// <summary>Gets the conditions.</summary>
    public IReadOnlyList<FeatureCondition> Conditions { get; }

    /// <summary>Gets the substitutions.</summary>
    public IReadOnlyList<FeatureSubstitution> Substitutions { get; }

    /// <summary>Tells whether every condition holds for normalized coordinates.</summary>
    /// <param name="coordinates">The normalized coordinates in F2DOT14.</param>
    /// <returns><see langword="true"/> when the record applies.</returns>
    public bool Matches(ReadOnlySpan<short> coordinates)
    {
        foreach (FeatureCondition condition in Conditions)
        {
            if (!condition.Matches(coordinates))
            {
                return false;
            }
        }

        return true;
    }
}

/// <summary>The feature variations table of GSUB or GPOS 1.1 (OpenType 1.9.1, "FeatureVariations table").</summary>
internal sealed class FeatureVariations
{
    private readonly FeatureVariationRecord[] _records;

    private FeatureVariations(FeatureVariationRecord[] records)
    {
        _records = records;
    }

    /// <summary>Gets the table of a font without feature variations.</summary>
    public static FeatureVariations Empty { get; } = new([]);

    /// <summary>Gets the number of records.</summary>
    public int Count => _records.Length;

    /// <summary>Gets a record.</summary>
    /// <param name="index">The index.</param>
    /// <returns>The record.</returns>
    public FeatureVariationRecord GetRecord(int index)
    {
        return _records[index];
    }

    /// <summary>Finds the first record whose conditions hold, which is the only one that applies.</summary>
    /// <param name="coordinates">The normalized coordinates in F2DOT14.</param>
    /// <returns>The index of the record, or -1 when none applies.</returns>
    public int FindMatch(ReadOnlySpan<short> coordinates)
    {
        for (int i = 0; i < _records.Length; i++)
        {
            if (_records[i].Matches(coordinates))
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>Parses a feature variations table.</summary>
    /// <param name="context">The table.</param>
    /// <param name="position">The position, or <see cref="LayoutData.None"/>.</param>
    /// <param name="featureCount">The number of features, to check indexes.</param>
    /// <param name="lookupCount">The number of lookups, to check the indexes of alternate features.</param>
    /// <returns>The table; <see cref="Empty"/> when there is none or it is invalid (PS1202 reported).</returns>
    internal static FeatureVariations Parse(LayoutContext context, long position, int featureCount, int lookupCount)
    {
        const string Path = "FeatureVariations";
        if (position == LayoutData.None)
        {
            return Empty;
        }

        ReadOnlySpan<byte> data = context.Span;
        if (!LayoutData.Fits(data, position, 8))
        {
            context.Fault(position, Path, "The feature variations table is truncated; it is ignored.");
            return Empty;
        }

        if (LayoutData.U16(data, position) != 1)
        {
            context.Fault(position, Path, "The feature variations version is not supported; the table is ignored.");
            return Empty;
        }

        uint count = LayoutData.U32(data, position + 4);
        if (!LayoutData.Fits(data, position + 8, count * 8L))
        {
            context.Fault(position, Path, "The feature variation records are truncated; the table is ignored.");
            return Empty;
        }

        if (!context.Charge(count, position, Path))
        {
            return Empty;
        }

        var records = new List<FeatureVariationRecord>((int)count);
        for (int i = 0; i < (int)count; i++)
        {
            long record = position + 8 + (i * 8L);
            string path = Path + "/" + LayoutData.Indexed("Record", i);
            IReadOnlyList<FeatureCondition>? conditions = ParseConditionSet(context, LayoutData.Offset32(data, position, record), path);
            IReadOnlyList<FeatureSubstitution>? substitutions = ParseSubstitutions(context, LayoutData.Offset32(data, position, record + 4), featureCount, lookupCount, path);
            if (conditions is null || substitutions is null)
            {
                // A record that cannot be read would select the wrong features; it never matches.
                records.Add(new FeatureVariationRecord([new FeatureCondition(0, 0, 0, 0)], []));
                continue;
            }

            records.Add(new FeatureVariationRecord(conditions, substitutions));
        }

        return new FeatureVariations([.. records]);
    }

    private static FeatureCondition[]? ParseConditionSet(LayoutContext context, long position, string path)
    {
        if (position == LayoutData.None)
        {
            return [];
        }

        ReadOnlySpan<byte> data = context.Span;
        string where = path + "/ConditionSet";
        if (!LayoutData.Fits(data, position, 2) || !LayoutData.Fits(data, position + 2, LayoutData.U16(data, position) * 4L))
        {
            context.Fault(position, where, "The condition set lies outside the table or is truncated; the record never matches.");
            return null;
        }

        int count = LayoutData.U16(data, position);
        if (!context.Charge(count, position, where))
        {
            return null;
        }

        var conditions = new FeatureCondition[count];
        for (int i = 0; i < count; i++)
        {
            long condition = LayoutData.Offset32(data, position, position + 2 + (i * 4L));
            if (condition == LayoutData.None || !LayoutData.Fits(data, condition, 2))
            {
                context.Fault(position, where, "A condition lies outside the table; the record never matches.");
                return null;
            }

            int format = LayoutData.U16(data, condition);
            if (format == 1 && !LayoutData.Fits(data, condition, 8))
            {
                context.Fault(condition, where, "A condition is truncated; the record never matches.");
                return null;
            }

            conditions[i] = format == 1
                ? new FeatureCondition(1, LayoutData.U16(data, condition + 2), LayoutData.S16(data, condition + 4), LayoutData.S16(data, condition + 6))
                : new FeatureCondition(format, 0, 0, 0);
        }

        return conditions;
    }

    private static List<FeatureSubstitution>? ParseSubstitutions(LayoutContext context, long position, int featureCount, int lookupCount, string path)
    {
        if (position == LayoutData.None)
        {
            return [];
        }

        ReadOnlySpan<byte> data = context.Span;
        string where = path + "/FeatureTableSubstitution";
        if (!LayoutData.Fits(data, position, 6) || !LayoutData.Fits(data, position + 6, LayoutData.U16(data, position + 4) * 6L))
        {
            context.Fault(position, where, "The feature table substitution lies outside the table or is truncated; the record never matches.");
            return null;
        }

        if (LayoutData.U16(data, position) != 1)
        {
            context.Fault(position, where, "The feature table substitution version is not supported; the record never matches.");
            return null;
        }

        int count = LayoutData.U16(data, position + 4);
        if (!context.Charge(count, position, where))
        {
            return null;
        }

        var substitutions = new List<FeatureSubstitution>(count);
        for (int i = 0; i < count; i++)
        {
            long record = position + 6 + (i * 6L);
            ushort featureIndex = LayoutData.U16(data, record);
            long alternate = LayoutData.Offset32(data, position, record + 2);
            string alternatePath = where + "/" + LayoutData.Indexed("Substitution", i);
            if (featureIndex >= featureCount || alternate == LayoutData.None)
            {
                context.Fault(record, alternatePath, "The substitution names a feature beyond the feature list or no alternate; it is ignored.");
                continue;
            }

            var feature = FeatureTable.Parse(context, alternate, LayoutData.None, lookupCount, alternatePath);
            if (feature is not null)
            {
                substitutions.Add(new FeatureSubstitution(featureIndex, feature));
            }
        }

        return substitutions;
    }
}

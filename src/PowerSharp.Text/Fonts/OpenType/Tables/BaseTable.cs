// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Text.Fonts.OpenType.Layout;

namespace PowerSharp.Text.Fonts.OpenType.Tables;

/// <summary>The tags of the <c>BASE</c> table: the baselines that OpenType registers (1.9.1, "Baseline tags") and the default script.</summary>
internal static class BaseTag
{
    /// <summary>The tag <c>BASE</c> of the table.</summary>
    public const uint Table = 0x42415345;

    /// <summary><c>romn</c>: the baseline of Latin, Cyrillic, Greek and similar scripts.</summary>
    public const uint Roman = 0x726F6D6E;

    /// <summary><c>ideo</c>: the bottom (horizontal text) or left (vertical text) edge of the ideographic em box.</summary>
    public const uint IdeographicEmBoxBottom = 0x6964656F;

    /// <summary><c>idtp</c>: the top (horizontal text) or right (vertical text) edge of the ideographic em box.</summary>
    public const uint IdeographicEmBoxTop = 0x69647470;

    /// <summary><c>icfb</c>: the bottom or left edge of the ideographic character face.</summary>
    public const uint IdeographicFaceBottom = 0x69636662;

    /// <summary><c>icft</c>: the top or right edge of the ideographic character face.</summary>
    public const uint IdeographicFaceTop = 0x69636674;

    /// <summary><c>hang</c>: the hanging baseline of Devanagari and similar scripts.</summary>
    public const uint Hanging = 0x68616E67;

    /// <summary><c>math</c>: the centre of the mathematical symbols.</summary>
    public const uint Math = 0x6D617468;

    /// <summary><c>DFLT</c>: the script tag of the default script.</summary>
    public const uint DefaultScript = 0x44464C54;
}

/// <summary>A <c>BaseCoord</c> table (OpenType 1.9.1, "BaseCoord tables"), formats 1 to 3.</summary>
/// <param name="Format">1: a coordinate; 2: a coordinate checked against a contour point of a reference glyph; 3: a coordinate with a device or variation-index table.</param>
/// <param name="Coordinate">The position in font units, on the y axis for the horizontal axis table and on the x axis for the vertical one.</param>
/// <param name="ReferenceGlyph">The glyph that holds the reference point (format 2), or 0.</param>
/// <param name="ReferencePoint">The contour point of <paramref name="ReferenceGlyph"/> whose coordinate overrides <paramref name="Coordinate"/> (format 2), or 0.</param>
/// <param name="Device">The device or variation-index table of the coordinate (format 3).</param>
internal readonly record struct BaseCoordinate(int Format, short Coordinate, ushort ReferenceGlyph, ushort ReferencePoint, DeviceTable Device);

/// <summary>The extents of a script, language system or feature: the lowest and highest coordinate its glyphs reach; either may be absent.</summary>
/// <param name="Min">The minimum coordinate, or <see langword="null"/>.</param>
/// <param name="Max">The maximum coordinate, or <see langword="null"/>.</param>
internal readonly record struct BaseExtents(BaseCoordinate? Min, BaseCoordinate? Max);

/// <summary>The extents that a <c>FeatMinMaxRecord</c> gives for a feature.</summary>
/// <param name="FeatureTag">The tag of the feature.</param>
/// <param name="Extents">The extents with the feature applied; an absent value means the value of the enclosing <c>MinMax</c> table.</param>
internal readonly record struct BaseFeatureExtents(uint FeatureTag, BaseExtents Extents);

/// <summary>A <c>MinMax</c> table (OpenType 1.9.1, "MinMax table"): the extents of a script or language system and of its features.</summary>
internal sealed class BaseMinMax
{
    internal BaseMinMax(BaseExtents extents, BaseFeatureExtents[] features)
    {
        Extents = extents;
        Features = features;
    }

    /// <summary>Gets the extents without a feature.</summary>
    public BaseExtents Extents { get; }

    /// <summary>Gets the extents of the features, in the order of the table.</summary>
    public IReadOnlyList<BaseFeatureExtents> Features { get; }

    /// <summary>Gets the extents for a feature.</summary>
    /// <param name="featureTag">The feature tag, or 0 for none.</param>
    /// <returns>The extents of the feature record; a minimum or maximum that the record does not give is taken from <see cref="Extents"/>.</returns>
    public BaseExtents GetExtents(uint featureTag)
    {
        if (featureTag != 0)
        {
            foreach (BaseFeatureExtents feature in Features)
            {
                if (feature.FeatureTag == featureTag)
                {
                    return new BaseExtents(feature.Extents.Min ?? Extents.Min, feature.Extents.Max ?? Extents.Max);
                }
            }
        }

        return Extents;
    }
}

/// <summary>The <c>MinMax</c> table of a language system of a script, see <see cref="BaseScript.LanguageSystems"/>.</summary>
/// <param name="LanguageTag">The language system tag.</param>
/// <param name="MinMax">The table.</param>
internal readonly record struct BaseLanguageSystem(uint LanguageTag, BaseMinMax MinMax);

/// <summary>A <c>BaseScript</c> table (OpenType 1.9.1, "BaseScript table"): the baseline positions and the extents of one script.</summary>
internal sealed class BaseScript
{
    internal BaseScript(uint tag, int defaultBaselineIndex, BaseCoordinate?[] baselines, BaseMinMax? defaultMinMax, BaseLanguageSystem[] languageSystems)
    {
        Tag = tag;
        DefaultBaselineIndex = defaultBaselineIndex;
        Baselines = baselines;
        DefaultMinMax = defaultMinMax;
        LanguageSystems = languageSystems;
    }

    /// <summary>Gets the script tag.</summary>
    public uint Tag { get; }

    /// <summary>Gets the index in <see cref="BaseAxis.BaselineTags"/> of the baseline that the glyphs of the script are designed on, or -1 when the script has none.</summary>
    public int DefaultBaselineIndex { get; }

    /// <summary>Gets the coordinate of each baseline of the axis, in the order of <see cref="BaseAxis.BaselineTags"/>; an entry is <see langword="null"/> when the script does not give the baseline or it is faulty.</summary>
    public IReadOnlyList<BaseCoordinate?> Baselines { get; }

    /// <summary>Gets the extents of the script, or <see langword="null"/> when it has none.</summary>
    public BaseMinMax? DefaultMinMax { get; }

    /// <summary>Gets the tables of the language systems that differ from the script, in the order of the table.</summary>
    public IReadOnlyList<BaseLanguageSystem> LanguageSystems { get; }

    /// <summary>Gets the extents of the script for a language system and a feature.</summary>
    /// <param name="languageTag">The language system tag, or 0 for the script itself; a language system the script does not list uses the script's table.</param>
    /// <param name="featureTag">The feature tag, or 0 for none.</param>
    /// <returns>The extents; both absent when the script has none.</returns>
    public BaseExtents GetExtents(uint languageTag, uint featureTag)
    {
        BaseMinMax? table = DefaultMinMax;
        if (languageTag != 0)
        {
            foreach (BaseLanguageSystem language in LanguageSystems)
            {
                if (language.LanguageTag == languageTag)
                {
                    table = language.MinMax;
                    break;
                }
            }
        }

        return table?.GetExtents(featureTag) ?? default;
    }
}

/// <summary>An <c>Axis</c> table (OpenType 1.9.1, "Axis tables"): the baseline tags and the scripts of the horizontal or the vertical layout direction.</summary>
internal sealed class BaseAxis
{
    internal BaseAxis(uint[] baselineTags, BaseScript[] scripts)
    {
        BaselineTags = baselineTags;
        Scripts = scripts;
    }

    /// <summary>Gets the baseline tags of the axis, such as <see cref="BaseTag.Roman"/>; the scripts give a coordinate for each of them.</summary>
    public IReadOnlyList<uint> BaselineTags { get; }

    /// <summary>Gets the scripts of the axis, in the order of the table.</summary>
    public IReadOnlyList<BaseScript> Scripts { get; }

    /// <summary>Finds a script.</summary>
    /// <param name="scriptTag">The script tag.</param>
    /// <param name="useDefault">Whether the script <c>DFLT</c> stands in for a script that the axis does not list.</param>
    /// <returns>The script, or <see langword="null"/>.</returns>
    public BaseScript? FindScript(uint scriptTag, bool useDefault = true)
    {
        BaseScript? fallback = null;
        foreach (BaseScript script in Scripts)
        {
            if (script.Tag == scriptTag)
            {
                return script;
            }

            if (script.Tag == BaseTag.DefaultScript)
            {
                fallback = script;
            }
        }

        return useDefault ? fallback : null;
    }

    /// <summary>Gets the coordinate of a baseline for a script.</summary>
    /// <param name="scriptTag">The script tag; a script the axis does not list uses <c>DFLT</c> when there is one.</param>
    /// <param name="baselineTag">The baseline tag.</param>
    /// <param name="coordinate">The coordinate.</param>
    /// <returns><see langword="true"/> when the script gives a coordinate for the baseline.</returns>
    public bool TryGetBaseline(uint scriptTag, uint baselineTag, out BaseCoordinate coordinate)
    {
        coordinate = default;
        BaseScript? script = FindScript(scriptTag);
        int index = IndexOfBaseline(baselineTag);
        if (script is null || index < 0 || index >= script.Baselines.Count || script.Baselines[index] is not BaseCoordinate found)
        {
            return false;
        }

        coordinate = found;
        return true;
    }

    /// <summary>Gets the baseline that the glyphs of a script are designed on.</summary>
    /// <param name="scriptTag">The script tag; a script the axis does not list uses <c>DFLT</c> when there is one.</param>
    /// <param name="baselineTag">The tag of the default baseline.</param>
    /// <returns><see langword="true"/> when the script names a default baseline that the axis lists.</returns>
    public bool TryGetDefaultBaseline(uint scriptTag, out uint baselineTag)
    {
        baselineTag = 0;
        BaseScript? script = FindScript(scriptTag);
        if (script is null || script.DefaultBaselineIndex < 0 || script.DefaultBaselineIndex >= BaselineTags.Count)
        {
            return false;
        }

        baselineTag = BaselineTags[script.DefaultBaselineIndex];
        return true;
    }

    /// <summary>Gets the extents of a script.</summary>
    /// <param name="scriptTag">The script tag; a script the axis does not list uses <c>DFLT</c> when there is one.</param>
    /// <param name="languageTag">The language system tag, or 0.</param>
    /// <param name="featureTag">The feature tag, or 0.</param>
    /// <returns>The extents; both absent when the script is not listed or has none.</returns>
    public BaseExtents GetExtents(uint scriptTag, uint languageTag = 0, uint featureTag = 0)
    {
        return FindScript(scriptTag)?.GetExtents(languageTag, featureTag) ?? default;
    }

    private int IndexOfBaseline(uint baselineTag)
    {
        for (int i = 0; i < BaselineTags.Count; i++)
        {
            if (BaselineTags[i] == baselineTag)
            {
                return i;
            }
        }

        return -1;
    }
}

/// <summary>
/// The baseline table <c>BASE</c>, versions 1.0 and 1.1 (OpenType 1.9.1, "BASE — Baseline table"; chapter 12 section 4.1,
/// FR-LYT-020): for the horizontal and the vertical layout direction the baseline tags, and for each script the coordinate of each
/// baseline, the default baseline and the minimum and maximum extents of the script, of its language systems and of its features.
/// Mixed-script line alignment uses it to put the glyphs of different scripts on one line.
/// </summary>
/// <remarks>
/// <para>
/// The table is parsed as a whole when it is loaded; the result is small (a few records per script). The structures reuse the
/// device-table reading and the validation budget of the layout tables (<see cref="LayoutContext"/>), because offsets let structures
/// share bytes. A fault disables only the structure that holds it, with PS1202: a tag list or script list whose count does not fit
/// the table is ignored, a script, language system or coordinate outside the table is ignored, a default baseline index beyond the
/// coordinates is dropped. A table shorter than its header or of another major version than 1 is ignored.
/// </para>
/// <para>
/// Version 1.1 adds an item variation store for variation-index tables of coordinates. It is checked (format 1, region list and
/// data offsets inside the table) and exposed as a position in the table; it is interpreted by the variation support of chapter 12
/// section 4.13 (T12.15.03). The table is immutable and thread-safe.
/// </para>
/// </remarks>
internal sealed class BaseTable
{
    private BaseTable(ReadOnlyMemory<byte> data, int minorVersion, BaseAxis? horizontal, BaseAxis? vertical, long variationStore)
    {
        Data = data;
        MinorVersion = minorVersion;
        HorizontalAxis = horizontal;
        VerticalAxis = vertical;
        ItemVariationStorePosition = variationStore;
    }

    /// <summary>Gets the minor version: 0 or 1 (later minor versions are read as 1).</summary>
    public int MinorVersion { get; }

    /// <summary>Gets the axis of horizontal text (whose baselines are y coordinates), or <see langword="null"/> when the table has none or it is invalid.</summary>
    public BaseAxis? HorizontalAxis { get; }

    /// <summary>Gets the axis of vertical text (whose baselines are x coordinates), or <see langword="null"/> when the table has none or it is invalid.</summary>
    public BaseAxis? VerticalAxis { get; }

    /// <summary>Gets the position of the item variation store (version 1.1), or <see cref="LayoutData.None"/>.</summary>
    public long ItemVariationStorePosition { get; }

    /// <summary>Gets the bytes of the table, which <see cref="ItemVariationStorePosition"/> indexes and the device tables of the coordinates refer to.</summary>
    public ReadOnlyMemory<byte> Data { get; }

    /// <summary>Loads the <c>BASE</c> table of a face.</summary>
    /// <param name="directory">The table directory of the face.</param>
    /// <param name="reporter">The reporter for PS1202.</param>
    /// <returns>The table, or <see langword="null"/> when the face has none or it is unusable (PS1202 reported).</returns>
    public static BaseTable? Load(SfntDirectory directory, DiagnosticsReporter reporter)
    {
        var context = LayoutContext.ForTable(directory, BaseTag.Table, reporter);
        return context is null ? null : Parse(context);
    }

    /// <summary>Parses a <c>BASE</c> table from its bytes.</summary>
    /// <param name="data">The table.</param>
    /// <param name="reporter">The reporter for PS1202.</param>
    /// <param name="partName">The name of the font file for diagnostics.</param>
    /// <param name="tableOffset">The offset of the table in the file, for diagnostics.</param>
    /// <param name="structure">The name of the table in diagnostics.</param>
    /// <returns>The table, or <see langword="null"/> when it is unusable (PS1202 reported).</returns>
    public static BaseTable? Parse(ReadOnlyMemory<byte> data, DiagnosticsReporter reporter, string? partName = null, long tableOffset = 0, string structure = "BASE")
    {
        return Parse(new LayoutContext(data, reporter, partName, tableOffset, structure));
    }

    /// <summary>Parses a <c>BASE</c> table.</summary>
    /// <param name="context">The table data and diagnostics.</param>
    /// <returns>The table, or <see langword="null"/> when it is unusable (PS1202 reported).</returns>
    public static BaseTable? Parse(LayoutContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        ReadOnlySpan<byte> data = context.Span;
        if (!LayoutData.Fits(data, 0, 8))
        {
            context.Fault(0, string.Empty, "The table is shorter than its header; it is ignored.");
            return null;
        }

        int major = LayoutData.U16(data, 0);
        int minor = LayoutData.U16(data, 2);
        if (major != 1)
        {
            context.Fault(0, string.Empty, "The major version " + major.ToString(CultureInfo.InvariantCulture) + " is not supported; the table is ignored.");
            return null;
        }

        BaseAxis? horizontal = ParseAxis(context, LayoutData.Offset16(data, 0, 4), "HorizAxis");
        BaseAxis? vertical = ParseAxis(context, LayoutData.Offset16(data, 0, 6), "VertAxis");
        long store = minor >= 1 && LayoutData.Fits(data, 0, 12) ? CheckVariationStore(context, LayoutData.Offset32(data, 0, 8)) : LayoutData.None;
        return new BaseTable(context.Data, minor >= 1 ? 1 : 0, horizontal, vertical, store);
    }

    private static BaseAxis? ParseAxis(LayoutContext context, long position, string path)
    {
        if (position == LayoutData.None)
        {
            return null;
        }

        ReadOnlySpan<byte> data = context.Span;
        if (!LayoutData.Fits(data, position, 4) || !context.Charge(1, position, path))
        {
            context.Fault(position, path, "The axis table lies outside the table; it is ignored.");
            return null;
        }

        uint[] tags = ParseTagList(context, LayoutData.Offset16(data, position, position), path + "/BaseTagList");
        BaseScript[] scripts = ParseScriptList(context, LayoutData.Offset16(data, position, position + 2), tags.Length, path + "/BaseScriptList");
        return new BaseAxis(tags, scripts);
    }

    private static uint[] ParseTagList(LayoutContext context, long position, string path)
    {
        if (position == LayoutData.None)
        {
            return [];
        }

        ReadOnlySpan<byte> data = context.Span;
        if (!LayoutData.Fits(data, position, 2) || !LayoutData.Fits(data, position + 2, LayoutData.U16(data, position) * 4L) || !context.Charge(LayoutData.U16(data, position), position, path))
        {
            context.Fault(position, path, "The baseline tag list lies outside the table or is truncated; it is ignored.");
            return [];
        }

        int count = LayoutData.U16(data, position);
        uint[] tags = new uint[count];
        for (int i = 0; i < count; i++)
        {
            tags[i] = LayoutData.U32(data, position + 2 + (i * 4L));
        }

        return tags;
    }

    private static BaseScript[] ParseScriptList(LayoutContext context, long position, int baselineCount, string path)
    {
        if (position == LayoutData.None)
        {
            return [];
        }

        ReadOnlySpan<byte> data = context.Span;
        if (!LayoutData.Fits(data, position, 2) || !LayoutData.Fits(data, position + 2, LayoutData.U16(data, position) * 6L) || !context.Charge(LayoutData.U16(data, position), position, path))
        {
            context.Fault(position, path, "The base script list lies outside the table or is truncated; it is ignored.");
            return [];
        }

        int count = LayoutData.U16(data, position);
        var scripts = new List<BaseScript>(count);
        for (int i = 0; i < count; i++)
        {
            long record = position + 2 + (i * 6L);
            string scriptPath = path + "/" + LayoutData.Indexed("BaseScript", i);
            long scriptPosition = LayoutData.Offset16(data, position, record + 4);
            if (scriptPosition == LayoutData.None)
            {
                context.Fault(record, scriptPath, "The base script has a null offset; it is ignored.");
                continue;
            }

            BaseScript? script = ParseScript(context, LayoutData.U32(data, record), scriptPosition, baselineCount, scriptPath);
            if (script is not null)
            {
                scripts.Add(script);
            }
        }

        return [.. scripts];
    }

    private static BaseScript? ParseScript(LayoutContext context, uint tag, long position, int baselineCount, string path)
    {
        ReadOnlySpan<byte> data = context.Span;
        if (!LayoutData.Fits(data, position, 6) || !LayoutData.Fits(data, position + 6, LayoutData.U16(data, position + 4) * 6L))
        {
            context.Fault(position, path, "The base script lies outside the table or is truncated; it is ignored.");
            return null;
        }

        int languageCount = LayoutData.U16(data, position + 4);
        if (!context.Charge(1L + languageCount, position, path))
        {
            return null;
        }

        (int defaultIndex, BaseCoordinate?[] baselines) = ParseBaseValues(context, LayoutData.Offset16(data, position, position), baselineCount, path + "/BaseValues");
        BaseMinMax? defaultMinMax = ParseMinMax(context, LayoutData.Offset16(data, position, position + 2), path + "/DefaultMinMax");
        var languages = new List<BaseLanguageSystem>(languageCount);
        for (int i = 0; i < languageCount; i++)
        {
            long record = position + 6 + (i * 6L);
            BaseMinMax? minMax = ParseMinMax(context, LayoutData.Offset16(data, position, record + 4), path + "/" + LayoutData.Indexed("BaseLangSys", i));
            if (minMax is not null)
            {
                languages.Add(new BaseLanguageSystem(LayoutData.U32(data, record), minMax));
            }
        }

        return new BaseScript(tag, defaultIndex, baselines, defaultMinMax, [.. languages]);
    }

    private static (int DefaultIndex, BaseCoordinate?[] Baselines) ParseBaseValues(LayoutContext context, long position, int baselineCount, string path)
    {
        if (position == LayoutData.None)
        {
            return (-1, []);
        }

        ReadOnlySpan<byte> data = context.Span;
        if (!LayoutData.Fits(data, position, 4) || !LayoutData.Fits(data, position + 4, LayoutData.U16(data, position + 2) * 2L) || !context.Charge(LayoutData.U16(data, position + 2), position, path))
        {
            context.Fault(position, path, "The base values lie outside the table or are truncated; they are ignored.");
            return (-1, []);
        }

        int defaultIndex = LayoutData.U16(data, position);
        int count = LayoutData.U16(data, position + 2);
        if (count != baselineCount)
        {
            context.Fault(position, path, "The number of baseline coordinates differs from the number of baseline tags of the axis; the coordinates that have no tag are ignored.");
        }

        var baselines = new BaseCoordinate?[Math.Min(count, baselineCount)];
        for (int i = 0; i < baselines.Length; i++)
        {
            baselines[i] = ParseCoordinate(context, LayoutData.Offset16(data, position, position + 4 + (i * 2L)), path + "/" + LayoutData.Indexed("BaseCoord", i));
        }

        if (defaultIndex >= baselines.Length)
        {
            context.Fault(position, path, "The default baseline index is beyond the baseline coordinates; the script has no default baseline.");
            defaultIndex = -1;
        }

        return (defaultIndex, baselines);
    }

    private static BaseMinMax? ParseMinMax(LayoutContext context, long position, string path)
    {
        if (position == LayoutData.None)
        {
            return null;
        }

        ReadOnlySpan<byte> data = context.Span;
        if (!LayoutData.Fits(data, position, 6) || !LayoutData.Fits(data, position + 6, LayoutData.U16(data, position + 4) * 8L) || !context.Charge(1L + LayoutData.U16(data, position + 4), position, path))
        {
            context.Fault(position, path, "The min/max table lies outside the table or is truncated; it is ignored.");
            return null;
        }

        var extents = new BaseExtents(
            ParseCoordinate(context, LayoutData.Offset16(data, position, position), path + "/MinCoord"),
            ParseCoordinate(context, LayoutData.Offset16(data, position, position + 2), path + "/MaxCoord"));
        int count = LayoutData.U16(data, position + 4);
        var features = new BaseFeatureExtents[count];
        for (int i = 0; i < count; i++)
        {
            long record = position + 6 + (i * 8L);
            string featurePath = path + "/" + LayoutData.Indexed("FeatMinMax", i);
            features[i] = new BaseFeatureExtents(
                LayoutData.U32(data, record),
                new BaseExtents(
                    ParseCoordinate(context, LayoutData.Offset16(data, position, record + 4), featurePath + "/MinCoord"),
                    ParseCoordinate(context, LayoutData.Offset16(data, position, record + 6), featurePath + "/MaxCoord")));
        }

        return new BaseMinMax(extents, features);
    }

    private static BaseCoordinate? ParseCoordinate(LayoutContext context, long position, string path)
    {
        if (position == LayoutData.None)
        {
            return null;
        }

        ReadOnlyMemory<byte> table = context.Data;
        ReadOnlySpan<byte> data = table.Span;
        int format = LayoutData.U16(data, position);
        int length = format switch
        {
            1 => 4,
            2 => 8,
            3 => 6,
            _ => 0,
        };
        if (length == 0 || !LayoutData.Fits(data, position, length))
        {
            context.Fault(position, path, length == 0 ? "The coordinate format is unknown; the coordinate is ignored." : "The coordinate lies outside the table; it is ignored.");
            return null;
        }

        short value = LayoutData.S16(data, position + 2);
        switch (format)
        {
            case 2:
                return new BaseCoordinate(2, value, LayoutData.U16(data, position + 4), LayoutData.U16(data, position + 6), default);
            case 3:
                long device = LayoutData.Offset16(data, position, position + 4);
                string? fault = DeviceTable.Validate(data, device);
                if (fault is not null)
                {
                    context.Fault(device, path + "/Device", fault);
                }

                return new BaseCoordinate(3, value, 0, 0, fault is null ? DeviceTable.Read(table, device) : default);
            default:
                return new BaseCoordinate(1, value, 0, 0, default);
        }
    }

    private static long CheckVariationStore(LayoutContext context, long position)
    {
        const string Path = "ItemVarStore";
        ReadOnlySpan<byte> data = context.Span;
        if (position == LayoutData.None)
        {
            return LayoutData.None;
        }

        if (!LayoutData.Fits(data, position, 8) || !LayoutData.Fits(data, position + 8, LayoutData.U16(data, position + 6) * 4L))
        {
            context.Fault(position, Path, "The item variation store lies outside the table or is truncated; it is ignored.");
            return LayoutData.None;
        }

        if (LayoutData.U16(data, position) != 1)
        {
            context.Fault(position, Path, "The item variation store format is unknown; it is ignored.");
            return LayoutData.None;
        }

        long regions = LayoutData.Offset32(data, position, position + 2);
        if (regions == LayoutData.None || !LayoutData.Fits(data, regions, 4))
        {
            context.Fault(position, Path, "The variation region list lies outside the table; the item variation store is ignored.");
            return LayoutData.None;
        }

        int count = LayoutData.U16(data, position + 6);
        for (int i = 0; i < count; i++)
        {
            long itemData = LayoutData.Offset32(data, position, position + 8 + (i * 4L));
            if (itemData == LayoutData.None || !LayoutData.Fits(data, itemData, 6))
            {
                context.Fault(position, Path, "An item variation data table lies outside the table; the item variation store is ignored.");
                return LayoutData.None;
            }
        }

        return position;
    }
}

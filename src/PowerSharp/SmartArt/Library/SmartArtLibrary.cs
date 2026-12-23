// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.SmartArt;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Resources;

namespace PowerSharp.SmartArt;

/// <summary>The layouts, color styles and quick styles that diagrams can be created with (spec 18 section 3.10). It is immutable and safe to use from several threads.</summary>
/// <remarks>The definitions are written by the PowerSharp team and reproduce what PowerPoint draws (docs/smartart/authoring.md). Each is read when it is first asked for, and every caller gets the same immutable object.</remarks>
public sealed partial class SmartArtLibrary
{
    private const string ResourcePrefix = "PowerSharp.SmartArt.";
    private static readonly Lazy<SmartArtLibrary> s_builtIn = new(static () => new SmartArtLibrary(), LazyThreadSafetyMode.ExecutionAndPublication);

    private readonly SmartArtLibraryTable<SmartArtLayout, SmartArtLayoutInfo, LayoutDefinition> _layouts;
    private readonly SmartArtLibraryTable<SmartArtColorStyle, SmartArtStyleInfo, ColorsDefinition> _colorStyles;
    private readonly SmartArtLibraryTable<SmartArtQuickStyle, SmartArtStyleInfo, QuickStyleDefinition> _quickStyles;

    // What With added, by identifier; the built-in tables are shared with the library it was called on.
    private readonly ImmutableDictionary<string, LayoutDefinition> _added;

    // Only BuiltIn and the tests, which count the reads, create one.
    internal SmartArtLibrary()
    {
        using JsonDocument layouts = OpenTable("layouts.json");
        using JsonDocument styles = OpenTable("styles.json");
        _layouts = new(layouts.RootElement.GetProperty("layouts"), CreateLayoutInfo, static path => ReadDefinition(path, LayoutDefinitionReader.Read));
        _colorStyles = new(styles.RootElement.GetProperty("colorStyles"), static (member, row) => CreateStyleInfo(member.ToString(), row), static path => ReadDefinition(path, ColorsDefinitionReader.Read));
        _quickStyles = new(styles.RootElement.GetProperty("quickStyles"), static (member, row) => CreateStyleInfo(member.ToString(), row), static path => ReadDefinition(path, QuickStyleDefinitionReader.Read));
        _added = ImmutableDictionary.Create<string, LayoutDefinition>(StringComparer.Ordinal);
        Layouts = _layouts.Infos;
    }

    private SmartArtLibrary(SmartArtLibrary library, LayoutDefinition added)
    {
        _layouts = library._layouts;
        _colorStyles = library._colorStyles;
        _quickStyles = library._quickStyles;
        _added = library._added.SetItem(added.UniqueId, added);

        var layouts = library.Layouts.ToList();
        int index = layouts.FindIndex(info => info.UniqueId == added.UniqueId);
        if (index < 0)
        {
            layouts.Add(CreateCustomInfo(added));
        }
        else
        {
            // A custom definition replaces an earlier one; a built-in entry keeps what is known about it and becomes available.
            layouts[index] = layouts[index].Layout == SmartArtLayout.Custom ? CreateCustomInfo(added) : layouts[index] with { IsAvailable = true };
        }

        Layouts = layouts.AsReadOnly();
    }

    /// <summary>Gets the library that ships with PowerSharp.</summary>
    public static SmartArtLibrary BuiltIn => s_builtIn.Value;

    /// <summary>Gets every layout: the 135 built-in ones by name, then those that <see cref="With"/> added. <see cref="SmartArtLayoutInfo.IsAvailable"/> tells which have a definition.</summary>
    public IReadOnlyList<SmartArtLayoutInfo> Layouts { get; }

    /// <summary>Gets the 38 color styles in the order of <see cref="SmartArtColorStyle"/>.</summary>
    public IReadOnlyList<SmartArtStyleInfo> ColorStyles => _colorStyles.Infos;

    /// <summary>Gets the 14 quick styles in the order of <see cref="SmartArtQuickStyle"/>.</summary>
    public IReadOnlyList<SmartArtStyleInfo> QuickStyles => _quickStyles.Infos;

    /// <summary>Gets how many definitions were read from the resources, for the tests.</summary>
    internal int ReadCount => _layouts.ReadCount + _colorStyles.ReadCount + _quickStyles.ReadCount;

    /// <summary>Gets the definition of a layout.</summary>
    /// <param name="layout">The layout.</param>
    /// <param name="definition">The definition when the result is <see langword="true"/>.</param>
    /// <returns><see langword="false"/> when the library has no definition of the layout, and for <see cref="SmartArtLayout.Custom"/>, which stands for many: use <see cref="TryGetLayout(string, out LayoutDefinition)"/>.</returns>
    public bool TryGetLayout(SmartArtLayout layout, [NotNullWhen(true)] out LayoutDefinition? definition)
    {
        definition = layout == SmartArtLayout.Custom ? null : _added.Values.FirstOrDefault(added => IdentifyLayout(added.UniqueId) == layout) ?? _layouts.Get(layout);
        return definition is not null;
    }

    /// <summary>Gets the definition of a layout, built-in or added by <see cref="With"/>.</summary>
    /// <param name="uniqueId">The identifier.</param>
    /// <param name="definition">The definition when the result is <see langword="true"/>.</param>
    /// <returns><see langword="false"/> when the library has no definition with the identifier.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="uniqueId"/> is <see langword="null"/>.</exception>
    public bool TryGetLayout(string uniqueId, [NotNullWhen(true)] out LayoutDefinition? definition)
    {
        ArgumentNullException.ThrowIfNull(uniqueId);
        return _added.TryGetValue(uniqueId, out definition) || TryGetLayout(IdentifyLayout(uniqueId), out definition);
    }

    /// <summary>Gets the definition of a color style.</summary>
    /// <param name="style">The color style.</param>
    /// <param name="definition">The definition when the result is <see langword="true"/>.</param>
    /// <returns><see langword="false"/> when the library has no definition of the style.</returns>
    public bool TryGetColors(SmartArtColorStyle style, [NotNullWhen(true)] out ColorsDefinition? definition)
    {
        definition = _colorStyles.Get(style);
        return definition is not null;
    }

    /// <summary>Gets the definition of a quick style.</summary>
    /// <param name="style">The quick style.</param>
    /// <param name="definition">The definition when the result is <see langword="true"/>.</param>
    /// <returns><see langword="false"/> when the library has no definition of the style.</returns>
    public bool TryGetQuickStyle(SmartArtQuickStyle style, [NotNullWhen(true)] out QuickStyleDefinition? definition)
    {
        definition = _quickStyles.Get(style);
        return definition is not null;
    }

    /// <summary>Finds the built-in layout with an identifier (FR-SMA-093).</summary>
    /// <param name="uniqueId">The identifier, compared ordinally. A suffix of <c>#</c> and a number, which PowerPoint adds to definitions that are not its own text, is ignored.</param>
    /// <returns>The layout, or <see cref="SmartArtLayout.Custom"/> when the identifier is not a built-in one.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="uniqueId"/> is <see langword="null"/>.</exception>
    public SmartArtLayout IdentifyLayout(string uniqueId)
    {
        ArgumentNullException.ThrowIfNull(uniqueId);
        return _layouts.Find(uniqueId) ?? SmartArtLayout.Custom;
    }

    /// <summary>Finds the built-in color style with an identifier, which is compared as in <see cref="IdentifyLayout"/>.</summary>
    /// <param name="uniqueId">The identifier.</param>
    /// <returns>The color style, or <see langword="null"/> when the identifier is not a built-in one.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="uniqueId"/> is <see langword="null"/>.</exception>
    public SmartArtColorStyle? IdentifyColors(string uniqueId)
    {
        ArgumentNullException.ThrowIfNull(uniqueId);
        return _colorStyles.Find(uniqueId);
    }

    /// <summary>Finds the built-in quick style with an identifier, which is compared as in <see cref="IdentifyLayout"/>.</summary>
    /// <param name="uniqueId">The identifier.</param>
    /// <returns>The quick style, or <see langword="null"/> when the identifier is not a built-in one.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="uniqueId"/> is <see langword="null"/>.</exception>
    public SmartArtQuickStyle? IdentifyQuickStyle(string uniqueId)
    {
        ArgumentNullException.ThrowIfNull(uniqueId);
        return _quickStyles.Find(uniqueId);
    }

    /// <summary>Returns a library that also has a layout definition of the caller; this library does not change (FR-SMA-102).</summary>
    /// <param name="custom">The definition. With the identifier of a built-in layout it takes the place of that layout.</param>
    /// <returns>The new library.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="custom"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The definition has no <see cref="LayoutDefinition.UniqueId"/>.</exception>
    public SmartArtLibrary With(LayoutDefinition custom)
    {
        ArgumentNullException.ThrowIfNull(custom);
        ArgumentException.ThrowIfNullOrEmpty(custom.UniqueId, nameof(custom));
        return new SmartArtLibrary(this, custom);
    }

    private static JsonDocument OpenTable(string name)
    {
        using Stream stream = typeof(SmartArtLibrary).Assembly.GetManifestResourceStream(ResourcePrefix + name) ?? throw new InvalidOperationException("The embedded resource " + ResourcePrefix + name + " is missing.");
        return JsonDocument.Parse(stream);
    }

    private static T ReadDefinition<T>(string path, Func<PptxReadContext, PptxPartReader, T?> read)
        where T : class
    {
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(DiagnosticsSinks.Null));
        var context = new PptxReadContext(scope);
        using PptxPartReader reader = context.OpenStream(EmbeddedXml.Open(ResourcePrefix + path.Replace('/', '.')), "/ppt/diagrams/library.xml", ownsStream: true);
        return read(context, reader) ?? throw new InvalidOperationException("The embedded SmartArt definition " + path + " cannot be read.");
    }

    private static SmartArtLayoutInfo CreateLayoutInfo(SmartArtLayout member, JsonElement row)
    {
        var info = new SmartArtLayoutInfo(
            member,
            Text(row, "uniqueId"),
            Text(row, "title"),
            ParseCategory(Text(row.GetProperty("categories")[0], "type")),
            Text(row, "priority"),
            row.GetProperty("defaultNodeCount").GetInt32(),
            row.GetProperty("recommendedMaxNodes").GetInt32(),
            row.GetProperty("displayedDepth").GetInt32(),
            row.GetProperty("supportsAssistants").GetBoolean(),
            row.GetProperty("pictureShapes").GetInt32(),
            row.GetProperty("definition").ValueKind != JsonValueKind.Null);
        LayoutTraits.Table.Add(info, new LayoutTraits(
            row.GetProperty("textCapacity") is { ValueKind: JsonValueKind.Number } capacity ? capacity.GetInt32() : null,
            Text(row, "primaryClass"),
            [.. row.GetProperty("supportedClasses").EnumerateArray().Select(static value => value.GetString()!)]));
        return info;
    }

    private static SmartArtStyleInfo CreateStyleInfo(string name, JsonElement row)
    {
        return new SmartArtStyleInfo(name, Text(row, "uniqueId"), Text(row, "title"), Text(row, "category"), row.GetProperty("definition").ValueKind != JsonValueKind.Null);
    }

    // Nothing was measured about a layout of the caller: it takes any number of nodes and starts with one.
    private static SmartArtLayoutInfo CreateCustomInfo(LayoutDefinition definition)
    {
        string title = definition.Titles.Count > 0 ? definition.Titles[0].Value : string.Empty;
        return new SmartArtLayoutInfo(SmartArtLayout.Custom, definition.UniqueId, title, definition.Categories.Count > 0 ? ParseCategory(definition.Categories[0].Type) : SmartArtCategory.Other, "P2", 1, int.MaxValue, 0, false, 0, true);
    }

    internal static SmartArtCategory ParseCategory(string token)
    {
        return token switch
        {
            "list" => SmartArtCategory.List,
            "process" => SmartArtCategory.Process,
            "cycle" => SmartArtCategory.Cycle,
            "hierarchy" => SmartArtCategory.Hierarchy,
            "relationship" => SmartArtCategory.Relationship,
            "matrix" => SmartArtCategory.Matrix,
            "pyramid" => SmartArtCategory.Pyramid,
            "picture" => SmartArtCategory.Picture,
            _ => SmartArtCategory.Other,
        };
    }

    private static string Text(JsonElement row, string property)
    {
        return row.GetProperty(property).GetString()!;
    }
}

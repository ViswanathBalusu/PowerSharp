// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Primitives;
using PowerSharp.SmartArt;
using ChildResult = PowerSharp.Formats.Pptx.SmartArt.DiagramContentReader.ChildResult;

namespace PowerSharp.Formats.Pptx.SmartArt;

/// <summary>
/// Reads <c>dgm:prSet</c> (SR-SMA-023 to SR-SMA-025). An attribute that is absent stays <see langword="null"/>, and one whose value is not valid is kept as it is.
/// </summary>
internal static class PropertySetReader
{
    private static readonly HashSet<string> s_variables = new(StringComparer.Ordinal)
    {
        "orgChart", "chMax", "chPref", "bulletEnabled", "dir", "hierBranch", "animOne", "animLvl", "resizeHandles",
    };

    public static PointPropertySet Read(DiagramContentReader content)
    {
        DiagramAttributes values = content.GetAttributes();
        var set = new PointPropertySet
        {
            PresentationAssociationId = values.String("presAssocID"),
            PresentationName = values.String("presName"),
            StyleLabel = values.String("presStyleLbl"),
            StyleIndex = values.Integer("presStyleIdx"),
            StyleCount = values.Integer("presStyleCnt"),
            LayoutTypeId = values.String("loTypeId"),
            LayoutCategoryId = values.String("loCatId"),
            QuickStyleTypeId = values.String("qsTypeId"),
            QuickStyleCategoryId = values.String("qsCatId"),
            ColorsTypeId = values.String("csTypeId"),
            ColorsCategoryId = values.String("csCatId"),
            Coherent3DOff = values.Boolean("coherent3DOff"),
            PlaceholderText = values.String("phldrT"),
            IsPlaceholder = values.Boolean("phldr"),
        };

        // Few points were moved by hand, so the record is only made for an element that has more attributes than were read.
        if (values.HasOthers)
        {
            set.CustomPlacement = new PointCustomPlacement
            {
                Angle = values.Integer("custAng"),
                FlipVertical = values.Boolean("custFlipVert"),
                FlipHorizontal = values.Boolean("custFlipHor"),
                SizeX = values.Integer("custSzX"),
                SizeY = values.Integer("custSzY"),
                ScaleX = values.Percentage("custScaleX"),
                ScaleY = values.Percentage("custScaleY"),
                CustomText = values.Boolean("custT"),
                LinearFactorX = values.Percentage("custLinFactX"),
                LinearFactorY = values.Percentage("custLinFactY"),
                NeighborFactorX = values.Percentage("custLinFactNeighborX"),
                NeighborFactorY = values.Percentage("custLinFactNeighborY"),
                RadialScale = values.Percentage("custRadScaleRad"),
                RadialIncrement = values.Percentage("custRadScaleInc"),
            };
        }

        if (!content.IsBare(values.IsRead))
        {
            ReadChildren(content, values, set);
        }

        return set;
    }

    private static void ReadChildren(DiagramContentReader content, DiagramAttributes values, PointPropertySet set)
    {
        content.ReadElement(set, values.IsRead, (namespaceUri, name) =>
        {
            switch (name)
            {
                case "presLayoutVars" when namespaceUri == DataModelReader.Dgm && set.LayoutVariables is null:
                    set.LayoutVariables = ReadVariables(content);
                    return ChildResult.Read;
                case "style" when namespaceUri == DataModelReader.Dgm && set.Style is null:
                    set.Style = content.ReadStyle();
                    return ChildResult.Read;
                default:
                    return ChildResult.Unread;
            }
        });
    }

    private static PointLayoutVariables ReadVariables(DiagramContentReader content)
    {
        var variables = new PointLayoutVariables();
        content.ReadElement(variables, static (_, _) => false, (namespaceUri, name) =>
        {
            if (namespaceUri != DataModelReader.Dgm || !s_variables.Contains(name))
            {
                return ChildResult.Unread;
            }

            DiagramAttributes values = content.GetAttributes();
            var variable = new PointLayoutVariable(name, values.String("val"));
            content.ReadElement(variable, values.IsRead, static (_, _) => ChildResult.Unread);
            variables.Add(variable);
            return ChildResult.Read;
        });
        return variables;
    }
}

/// <summary>The attributes of the element that the reader is on. It remembers which of them gave a value, so that the others can be kept as they are.</summary>
internal sealed class DiagramAttributes
{
    private const int MaxSharedText = 63;

    // ST_PrSetCustVal is a percentage without bounds.
    private static readonly PptxValueReader.PercentageRange s_customValue = new("ST_PrSetCustVal", int.MinValue, int.MaxValue);

    private readonly PptxPartReader _reader;
    private readonly PptxValueReader _values;
    private readonly HashSet<string> _read = new(StringComparer.Ordinal);

    // The points and connections of a diagram name each other by their IDs, so that each ID stands in several attributes; equal texts become one string.
    private readonly HashSet<string> _texts = new(StringComparer.Ordinal);
    private readonly char[] _text = new char[MaxSharedText + 1];

    public DiagramAttributes(DiagramContentReader content)
    {
        _reader = content.Reader;
        _values = new PptxValueReader(content.Context, _reader);
        IsRead = (namespaceUri, name) => namespaceUri.Length == 0 && _read.Contains(name);
    }

    public Func<string, string, bool> IsRead { get; }

    /// <summary>Gets a value indicating whether the element has attributes that gave no value yet; declarations of namespaces count too. Without one an optional attribute need not be looked up.</summary>
    public bool HasOthers => _reader.AttributeCount > _read.Count;

    /// <summary>Starts with the element that the reader is on.</summary>
    public void Start()
    {
        _ = _reader.MoveToElement();
        _read.Clear();
    }

    public string? String(string name)
    {
        string? value = HasOthers ? Text(name) : null;
        return Keep(name, value is not null) ? value : null;
    }

    public string RequiredString(string name)
    {
        // The reader of the values reports a missing one, and decodes an escape.
        string? text = Text(name);
        if (text is null || text.Contains('_', StringComparison.Ordinal))
        {
            return Keep(name, _values.TryReadString(name, out string? value, required: true)) ? value! : string.Empty;
        }

        _ = Keep(name, isRead: true);
        return text;
    }

    public int? Integer(string name)
    {
        return HasOthers && Keep(name, _values.TryReadInteger(name, int.MinValue, int.MaxValue, out long value)) ? (int)value : null;
    }

    public uint RequiredUnsigned(string name)
    {
        return Keep(name, _values.TryReadInteger(name, 0, uint.MaxValue, out long value, required: true)) ? (uint)value : 0;
    }

    public bool? Boolean(string name)
    {
        return HasOthers && Keep(name, _values.TryReadBoolean(name, out bool value)) ? value : null;
    }

    public int? Percentage(string name)
    {
        return HasOthers && Keep(name, _values.TryReadPercentage(name, s_customValue, out Ratio value)) ? value.Units : null;
    }

    // An attribute of the element as a string that all attributes with the same text share.
    private string? Text(string name)
    {
        if (!_reader.CanReadValueChunk)
        {
            return _reader.GetAttribute(name);
        }

        if (!_reader.MoveToAttribute(name))
        {
            return null;
        }

        // The value of an attribute has been read whole, so that one call gives all of it, or as much as there is room for.
        int length = _reader.ReadValueChunk(_text, 0, _text.Length);

        _ = _reader.MoveToElement();
        if (length > MaxSharedText)
        {
            return _reader.GetAttribute(name);
        }

        ReadOnlySpan<char> text = _text.AsSpan(0, length);
        if (!_texts.GetAlternateLookup<ReadOnlySpan<char>>().TryGetValue(text, out string? shared))
        {
            shared = text.ToString();
            _ = _texts.Add(shared);
        }

        return shared;
    }

    private bool Keep(string name, bool isRead)
    {
        if (isRead)
        {
            _ = _read.Add(name);
        }

        return isRead;
    }
}

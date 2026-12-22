// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.ComponentModel;

namespace PowerSharp.SmartArt;

/// <summary>
/// The iteration attributes of <c>dgm:presOf</c>, <c>dgm:forEach</c> and <c>dgm:if</c>, each a list with one entry per navigation
/// step (FR-SMA-071, SR-SMA-056). A list that is not given is the schema default: one entry.
/// </summary>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public readonly record struct Iteration
{
    private static readonly IReadOnlyList<AxisType> s_axis = Array.AsReadOnly([AxisType.None]);
    private static readonly IReadOnlyList<ElementTypeFilter> s_pointType = Array.AsReadOnly([ElementTypeFilter.All]);
    private static readonly IReadOnlyList<bool> s_hideLastTransition = Array.AsReadOnly([true]);
    private static readonly IReadOnlyList<int> s_one = Array.AsReadOnly([1]);
    private static readonly IReadOnlyList<int> s_zero = Array.AsReadOnly([0]);

    private readonly IReadOnlyList<AxisType>? _axis;
    private readonly IReadOnlyList<ElementTypeFilter>? _pointType;
    private readonly IReadOnlyList<bool>? _hideLastTransition;
    private readonly IReadOnlyList<int>? _start;
    private readonly IReadOnlyList<int>? _count;
    private readonly IReadOnlyList<int>? _step;

    /// <summary>Initializes the attributes; an argument that is <see langword="null"/> is the schema default. The lists are copied.</summary>
    /// <param name="axis">The <c>axis</c> list.</param>
    /// <param name="pointType">The <c>ptType</c> list.</param>
    /// <param name="hideLastTransition">The <c>hideLastTrans</c> list.</param>
    /// <param name="start">The <c>st</c> list.</param>
    /// <param name="count">The <c>cnt</c> list; 0 means all.</param>
    /// <param name="step">The <c>step</c> list.</param>
    public Iteration(
        IReadOnlyList<AxisType>? axis = null,
        IReadOnlyList<ElementTypeFilter>? pointType = null,
        IReadOnlyList<bool>? hideLastTransition = null,
        IReadOnlyList<int>? start = null,
        IReadOnlyList<int>? count = null,
        IReadOnlyList<int>? step = null)
    {
        _axis = axis is null ? null : DefinitionList.Copy(axis);
        _pointType = pointType is null ? null : DefinitionList.Copy(pointType);
        _hideLastTransition = hideLastTransition is null ? null : DefinitionList.Copy(hideLastTransition);
        _start = start is null ? null : DefinitionList.Copy(start);
        _count = count is null ? null : DefinitionList.Copy(count);
        _step = step is null ? null : DefinitionList.Copy(step);
    }

    /// <summary>Gets the <c>axis</c> list.</summary>
    public IReadOnlyList<AxisType> Axis => _axis ?? s_axis;

    /// <summary>Gets the <c>ptType</c> list.</summary>
    public IReadOnlyList<ElementTypeFilter> PointType => _pointType ?? s_pointType;

    /// <summary>Gets the <c>hideLastTrans</c> list.</summary>
    public IReadOnlyList<bool> HideLastTransition => _hideLastTransition ?? s_hideLastTransition;

    /// <summary>Gets the <c>st</c> list.</summary>
    public IReadOnlyList<int> Start => _start ?? s_one;

    /// <summary>Gets the <c>cnt</c> list; 0 means all.</summary>
    public IReadOnlyList<int> Count => _count ?? s_zero;

    /// <summary>Gets the <c>step</c> list.</summary>
    public IReadOnlyList<int> Step => _step ?? s_one;

    // The lists that were given, each null for the schema default.
    internal IReadOnlyList<AxisType>? DeclaredAxis => _axis;

    internal IReadOnlyList<ElementTypeFilter>? DeclaredPointType => _pointType;

    internal IReadOnlyList<bool>? DeclaredHideLastTransition => _hideLastTransition;

    internal IReadOnlyList<int>? DeclaredStart => _start;

    internal IReadOnlyList<int>? DeclaredCount => _count;

    internal IReadOnlyList<int>? DeclaredStep => _step;

    // Parses the attributes as written (null when absent). A value that cannot be expressed, an unknown token or an entry that
    // is no number, goes to raw under the attribute name; a list with a bad number or boolean keeps the default.
    internal static Iteration Parse(
        string? axis, string? pointType, string? hideLastTransition, string? start, string? count, string? step, IDictionary<string, string> raw)
    {
        int[]? counts = Values<int>(count, "cnt", TryParseUnsigned, raw);
        if (counts is not null && Array.IndexOf(counts, int.MaxValue) >= 0)
        {
            raw["cnt"] = count!;
        }

        return new Iteration(
            Tokens<AxisType>(axis, "axis", AxisType.Unknown, raw),
            Tokens<ElementTypeFilter>(pointType, "ptType", ElementTypeFilter.Unknown, raw),
            Values<bool>(hideLastTransition, "hideLastTrans", DiagramTokens.TryParseBoolean, raw),
            Values<int>(start, "st", DiagramTokens.TryParseInteger, raw),
            counts,
            Values<int>(step, "step", DiagramTokens.TryParseInteger, raw));
    }

    private delegate bool TryParseValue<T>(string text, out T value);

    // xsd:unsignedInt; a count beyond Int32 is as unlimited as the largest Int32.
    private static bool TryParseUnsigned(string text, out int value)
    {
        bool parsed = uint.TryParse(text, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out uint number);
        value = (int)Math.Min(number, int.MaxValue);
        return parsed;
    }

    private static TEnum[]? Tokens<TEnum>(string? value, string name, TEnum unknown, IDictionary<string, string> raw)
        where TEnum : unmanaged, Enum
    {
        if (value is null)
        {
            return null;
        }

        TEnum[] members = DiagramTokens.ParseList<TEnum>(value);
        if (Array.IndexOf(members, unknown) >= 0)
        {
            raw[name] = value;
        }

        return members;
    }

    private static T[]? Values<T>(string? value, string name, TryParseValue<T> parse, IDictionary<string, string> raw)
    {
        if (value is null)
        {
            return null;
        }

        string[] tokens = DiagramTokens.Split(value);
        var result = new T[tokens.Length];
        for (int i = 0; i < tokens.Length; i++)
        {
            if (!parse(tokens[i], out result[i]))
            {
                raw[name] = value;
                return null;
            }
        }

        return result;
    }
}

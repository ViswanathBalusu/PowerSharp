// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace PowerSharp.SmartArt;

/// <summary>The type of the value of an algorithm parameter.</summary>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public enum ParameterValueKind
{
    /// <summary>A token of an enumeration.</summary>
    Enumeration = 0,

    /// <summary>A number.</summary>
    Number = 1,

    /// <summary>An integer.</summary>
    WholeNumber = 2,

    /// <summary>A boolean.</summary>
    Boolean = 3,

    /// <summary>A space-separated list of <see cref="DiagramConnectorPoint"/> tokens.</summary>
    ConnectorPointList = 4,

    /// <summary>A string, such as the name of a layout node, or the value of an unknown parameter.</summary>
    Text = 5,
}

/// <summary>
/// Typed access to algorithm parameters (FR-SMA-072). A getter returns the caller's default when the parameter is absent or its
/// value does not fit the type; <see cref="AlgorithmParameter.Value"/> keeps the value as written. The first parameter with an identifier counts.
/// </summary>
/// <remarks>
/// ECMA-376 Part 1 (5th edition, sections 21.4.2.20 and 21.4.7) gives <c>val</c> as the union <c>ST_ParameterVal</c> and assigns
/// neither a value type nor a default to any parameter. The type of each parameter here follows from the name of the value
/// enumeration or from the description of the parameter; where the description names none (<c>lnSp*</c>) a number is assumed,
/// <c>alignTx</c> stays text, and <c>begPts</c> and <c>endPts</c> are read as lists. Defaults are the caller's.
/// </remarks>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public static class AlgorithmParameterExtensions
{
    /// <summary>Returns the type of the value of a parameter.</summary>
    /// <param name="id">The identifier.</param>
    /// <returns>The type; <see cref="ParameterValueKind.Text"/> for names and unknown parameters.</returns>
    public static ParameterValueKind GetValueKind(this ParameterId id)
    {
        if (EnumerationOf(id) is not null)
        {
            return ParameterValueKind.Enumeration;
        }

        return id switch
        {
            ParameterId.BreakpointFixedValue or ParameterId.StartBulletLevel => ParameterValueKind.WholeNumber,
            ParameterId.StartAngle or ParameterId.SpanAngle or ParameterId.AspectRatio
                or ParameterId.LineSpacingParent or ParameterId.LineSpacingAfterParentParagraph
                or ParameterId.LineSpacingChildren or ParameterId.LineSpacingAfterChildParagraph => ParameterValueKind.Number,
            ParameterId.RouteShortestDistance => ParameterValueKind.Boolean,
            ParameterId.BeginPoints or ParameterId.EndPoints => ParameterValueKind.ConnectorPointList,
            _ => ParameterValueKind.Text,
        };
    }

    /// <summary>Returns the value of an enumeration parameter.</summary>
    /// <typeparam name="TEnum">The enumeration of the parameter, such as <see cref="DiagramLinearDirection"/> for <see cref="ParameterId.LinearDirection"/>.</typeparam>
    /// <param name="algorithm">The algorithm.</param>
    /// <param name="id">The identifier.</param>
    /// <param name="defaultValue">The value when the parameter is absent or unknown.</param>
    /// <returns>The value.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="algorithm"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><typeparamref name="TEnum"/> is not the enumeration of <paramref name="id"/>.</exception>
    public static TEnum GetEnum<TEnum>(this AlgorithmElement algorithm, ParameterId id, TEnum defaultValue)
        where TEnum : unmanaged, Enum
    {
        if (EnumerationOf(id) != typeof(TEnum))
        {
            throw new ArgumentException("The parameter does not have a value of this enumeration.", nameof(id));
        }

        if (!algorithm.TryGetValue(id, out string? text))
        {
            return defaultValue;
        }

        TEnum value = DiagramTokens.Parse<TEnum>(text);

        // Unknown is the member after the last token.
        return Unsafe.As<TEnum, int>(ref value) < DiagramTokens.Tokens<TEnum>().Count ? value : defaultValue;
    }

    /// <summary>Returns the value of a number parameter.</summary>
    /// <param name="algorithm">The algorithm.</param>
    /// <param name="id">The identifier.</param>
    /// <param name="defaultValue">The value when the parameter is absent or no number.</param>
    /// <returns>The value.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="algorithm"/> is <see langword="null"/>.</exception>
    public static double GetDouble(this AlgorithmElement algorithm, ParameterId id, double defaultValue)
    {
        return algorithm.TryGetValue(id, out string? text) && DiagramTokens.TryParseDouble(text, out double value) ? value : defaultValue;
    }

    /// <summary>Returns the value of an integer parameter.</summary>
    /// <param name="algorithm">The algorithm.</param>
    /// <param name="id">The identifier.</param>
    /// <param name="defaultValue">The value when the parameter is absent or no integer.</param>
    /// <returns>The value.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="algorithm"/> is <see langword="null"/>.</exception>
    public static int GetInteger(this AlgorithmElement algorithm, ParameterId id, int defaultValue)
    {
        return algorithm.TryGetValue(id, out string? text) && DiagramTokens.TryParseInteger(text, out int value) ? value : defaultValue;
    }

    /// <summary>Returns the value of a boolean parameter.</summary>
    /// <param name="algorithm">The algorithm.</param>
    /// <param name="id">The identifier.</param>
    /// <param name="defaultValue">The value when the parameter is absent or no boolean.</param>
    /// <returns>The value.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="algorithm"/> is <see langword="null"/>.</exception>
    public static bool GetBoolean(this AlgorithmElement algorithm, ParameterId id, bool defaultValue)
    {
        return algorithm.TryGetValue(id, out string? text) && DiagramTokens.TryParseBoolean(text, out bool value) ? value : defaultValue;
    }

    /// <summary>Returns the value of a connection point list, <see cref="ParameterId.BeginPoints"/> or <see cref="ParameterId.EndPoints"/>.</summary>
    /// <param name="algorithm">The algorithm.</param>
    /// <param name="id">The identifier.</param>
    /// <returns>The points; empty when the parameter is absent or any entry is unknown.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="algorithm"/> is <see langword="null"/>.</exception>
    public static IReadOnlyList<DiagramConnectorPoint> GetConnectorPoints(this AlgorithmElement algorithm, ParameterId id)
    {
        if (!algorithm.TryGetValue(id, out string? text))
        {
            return [];
        }

        DiagramConnectorPoint[] points = DiagramTokens.ParseList<DiagramConnectorPoint>(text);
        return Array.IndexOf(points, DiagramConnectorPoint.Unknown) < 0 ? DefinitionList.Copy(points) : [];
    }

    /// <summary>Returns the value of a parameter as written.</summary>
    /// <param name="algorithm">The algorithm.</param>
    /// <param name="id">The identifier.</param>
    /// <param name="value">The value, or <see langword="null"/> when the parameter is absent.</param>
    /// <returns><see langword="true"/> when the parameter is present.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="algorithm"/> is <see langword="null"/>.</exception>
    public static bool TryGetValue(this AlgorithmElement algorithm, ParameterId id, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out string? value)
    {
        ArgumentNullException.ThrowIfNull(algorithm);
        foreach (AlgorithmParameter parameter in algorithm.Parameters)
        {
            if (parameter.Id == id)
            {
                value = parameter.Value;
                return true;
            }
        }

        value = null;
        return false;
    }

    /// <summary>Returns whether a parameter and its value are of the standard; a getter returns its default otherwise (FR-SMA-184).</summary>
    internal static bool IsUnderstood(this AlgorithmParameter parameter)
    {
        if (EnumerationOf(parameter.Id) is { } enumeration)
        {
            return DiagramTokens.IsKnown(enumeration, parameter.Value);
        }

        return parameter.Id != ParameterId.Unknown && parameter.Id.GetValueKind() switch
        {
            ParameterValueKind.Number => DiagramTokens.TryParseDouble(parameter.Value, out _),
            ParameterValueKind.WholeNumber => DiagramTokens.TryParseInteger(parameter.Value, out _),
            ParameterValueKind.Boolean => DiagramTokens.TryParseBoolean(parameter.Value, out _),
            ParameterValueKind.ConnectorPointList => Array.IndexOf(DiagramTokens.ParseList<DiagramConnectorPoint>(parameter.Value), DiagramConnectorPoint.Unknown) < 0,
            _ => true,
        };
    }

    private static Type? EnumerationOf(ParameterId id)
    {
        return id switch
        {
            ParameterId.HorizontalAlignment => typeof(DiagramHorizontalAlignment),
            ParameterId.VerticalAlignment => typeof(DiagramVerticalAlignment),
            ParameterId.ChildDirection => typeof(DiagramChildDirection),
            ParameterId.ChildAlignment => typeof(DiagramChildAlignment),
            ParameterId.SecondaryChildAlignment => typeof(DiagramSecondaryChildAlignment),
            ParameterId.LinearDirection => typeof(DiagramLinearDirection),
            ParameterId.SecondaryLinearDirection => typeof(DiagramSecondaryLinearDirection),
            ParameterId.StartingElement => typeof(DiagramStartingElement),
            ParameterId.BendPoint => typeof(DiagramBendPoint),
            ParameterId.ConnectorRouting => typeof(DiagramConnectorRouting),
            ParameterId.BeginArrowheadStyle or ParameterId.EndArrowheadStyle => typeof(DiagramArrowheadStyle),
            ParameterId.ConnectorDimension => typeof(DiagramConnectorDimension),
            ParameterId.RotationPath => typeof(DiagramRotationPath),
            ParameterId.CenterShapeMapping => typeof(DiagramCenterShapeMapping),
            ParameterId.NodeHorizontalAlignment => typeof(DiagramNodeHorizontalAlignment),
            ParameterId.NodeVerticalAlignment => typeof(DiagramNodeVerticalAlignment),
            ParameterId.Fallback => typeof(DiagramFallbackDimension),
            ParameterId.TextDirection => typeof(DiagramTextDirection),
            ParameterId.PyramidAccentPosition => typeof(DiagramPyramidAccentPosition),
            ParameterId.PyramidAccentTextMargin => typeof(DiagramPyramidAccentTextMargin),
            ParameterId.TextBlockDirection => typeof(DiagramTextBlockDirection),
            ParameterId.TextAnchorHorizontal or ParameterId.TextAnchorHorizontalChildren => typeof(DiagramTextAnchorHorizontal),
            ParameterId.TextAnchorVertical or ParameterId.TextAnchorVerticalChildren => typeof(DiagramTextAnchorVertical),
            ParameterId.ParentTextLeftToRightAlignment or ParameterId.ParentTextRightToLeftAlignment
                or ParameterId.ShapeTextLeftToRightAlignmentChildren or ParameterId.ShapeTextRightToLeftAlignmentChildren => typeof(DiagramTextAlignment),
            ParameterId.AutoTextRotation => typeof(DiagramAutoTextRotation),
            ParameterId.GrowDirection => typeof(DiagramGrowDirection),
            ParameterId.FlowDirection => typeof(DiagramFlowDirection),
            ParameterId.ContinueDirection => typeof(DiagramContinueDirection),
            ParameterId.Breakpoint => typeof(DiagramBreakpoint),
            ParameterId.Offset => typeof(DiagramOffset),
            ParameterId.HierarchyAlignment => typeof(DiagramHierarchyAlignment),
            _ => null,
        };
    }
}

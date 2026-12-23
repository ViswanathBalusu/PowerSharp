// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Formats.Odf.Slides;
using PowerSharp.Formats.Odf.Styles;
using PowerSharp.Formats.Odf.Values;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Formats.Odf.Geometry;

/// <summary>The content of a <c>draw:enhanced-geometry</c>, not yet interpreted.</summary>
internal sealed class EnhancedGeometry
{
    private readonly OdfStyleElement _element;

    private EnhancedGeometry(OdfStyleElement element, DiagnosticLocation? location)
    {
        _element = element;
        Location = location;
    }

    /// <summary>Gets the element, to preserve it.</summary>
    public OdfStyleElement Element => _element;

    /// <summary>Gets where the element is, or <see langword="null"/>.</summary>
    public DiagnosticLocation? Location { get; }

    /// <summary>Gets the name of the shape type (<c>draw:type</c>), or <see langword="null"/>.</summary>
    public string? Type => Get("type");

    /// <summary>Gets the path, or <see langword="null"/> when the element has none.</summary>
    public string? Path => Get("enhanced-path") is { } path && !string.IsNullOrWhiteSpace(path) ? path : null;

    /// <summary>Gets the coordinate space; without a valid one it is empty.</summary>
    public OdfViewBox ViewBox { get; private init; }

    /// <summary>Gets the values of <c>draw:modifiers</c>.</summary>
    public required IReadOnlyList<double> Modifiers { get; init; }

    /// <summary>Gets the equations.</summary>
    public required IReadOnlyList<(string Name, string? Formula)> Equations { get; init; }

    /// <summary>Gets the handles.</summary>
    public required IReadOnlyList<OdfStyleElement> Handles { get; init; }

    /// <summary>Gets the horizontal stretch point, or <see langword="null"/>.</summary>
    public double? StretchX => GetNumber("path-stretchpoint-x");

    /// <summary>Gets the vertical stretch point, or <see langword="null"/>.</summary>
    public double? StretchY => GetNumber("path-stretchpoint-y");

    /// <summary>Gets a value indicating whether the text follows the path (<c>draw:text-path</c>).</summary>
    public bool IsTextPath => GetBoolean("text-path");

    /// <summary>Reads the element.</summary>
    /// <param name="element">The element.</param>
    /// <param name="document">The context of the document, for the limits.</param>
    /// <param name="location">Where the element is, or <see langword="null"/>.</param>
    /// <returns>The content.</returns>
    /// <exception cref="ResourceLimitExceededException">There are more equations or modifiers than <see cref="OdpLimits.MaxEquationsPerShape"/> (PS0511).</exception>
    public static EnhancedGeometry Read(OdfStyleElement element, OdfReadContext document, DiagnosticLocation? location)
    {
        ArgumentNullException.ThrowIfNull(element);
        ArgumentNullException.ThrowIfNull(document);
        var equations = new List<(string Name, string? Formula)>();
        var handles = new List<OdfStyleElement>();
        foreach (OdfStyleElement child in element.Children)
        {
            if (child.Is(OdfNamespace.Draw, "equation"))
            {
                document.Limits.RequireEquations(document.Scope.Diagnostics, equations.Count + 1L, location);
                if (child.GetAttribute(OdfNamespace.Draw, "name") is { Length: > 0 } name)
                {
                    equations.Add((name, child.GetAttribute(OdfNamespace.Draw, "formula")));
                }
            }
            else if (child.Is(OdfNamespace.Draw, "handle"))
            {
                handles.Add(child);
            }
        }

        var modifiers = new List<double>();
        foreach (OdfExpression value in EnhancedPathParser.ParseList(element.GetAttribute(OdfNamespace.Draw, "modifiers"), int.MaxValue))
        {
            document.Limits.RequireEquations(document.Scope.Diagnostics, modifiers.Count + 1L, location);
            modifiers.Add(value.Kind == OdfExpressionKind.Number ? value.Number : 0);
        }

        string? viewBox = element.GetAttribute(OdfNamespace.Svg, "viewBox");
        if (!OdfPathGeometry.TryReadViewBox(viewBox, out OdfViewBox box) && viewBox is not null)
        {
            OdfValueSupport.ReportInvalid(document.Scope, "svg:viewBox", location);
        }

        return new EnhancedGeometry(element, location) { ViewBox = box, Modifiers = modifiers, Equations = equations, Handles = handles };
    }

    /// <summary>Gets an attribute in the <c>draw:</c> namespace.</summary>
    /// <param name="localName">The local name.</param>
    /// <returns>The value, or <see langword="null"/>.</returns>
    public string? Get(string localName)
    {
        return _element.GetAttribute(OdfNamespace.Draw, localName);
    }

    /// <summary>Gets a number in the <c>draw:</c> namespace.</summary>
    /// <param name="localName">The local name.</param>
    /// <returns>The value, or <see langword="null"/> when it is missing or no finite number.</returns>
    public double? GetNumber(string localName)
    {
        return OdfNumber.TryParseDouble(Get(localName), out double value) && double.IsFinite(value) ? value : null;
    }

    /// <summary>Gets a Boolean in the <c>draw:</c> namespace.</summary>
    /// <param name="localName">The local name.</param>
    /// <returns><see langword="true"/> when the value is true.</returns>
    public bool GetBoolean(string localName)
    {
        return OdfBoolean.TryParse(Get(localName), out bool value) && value;
    }
}

// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using PowerSharp.Formats.Pptx.Parts;
using PowerSharp.Shapes;

namespace PowerSharp.Formats.Pptx.Shapes;

/// <summary>
/// The unknown attributes and children that the shape keeps for the guides, handles, connection sites, commands and points of its geometry (<see cref="ValueElementContent"/>, FR-PPTX-100, FR-PPTX-101), looked up once for
/// a write, because a geometry can have very many of these elements and nearly none has such content.
/// </summary>
internal sealed class GeometryElementContent
{
    /// <summary>The path of <c>a:prstGeom</c>.</summary>
    public const string Preset = "prstGeom";

    /// <summary>The path of <c>a:custGeom</c>.</summary>
    public const string Custom = "custGeom";

    private readonly ShapeWriteServices _services;
    private readonly Dictionary<string, List<PreservedPayload>>? _byPath;
    private readonly Dictionary<string, int> _seen = new(StringComparer.Ordinal);

    /// <summary>Finds what the shape keeps for the elements of a geometry.</summary>
    /// <param name="services">The services of the write.</param>
    /// <param name="shape">The shape.</param>
    /// <param name="geometry">The path of the geometry element.</param>
    public GeometryElementContent(ShapeWriteServices services, Shape shape, string geometry)
    {
        _services = services;
        if (shape.PreservedOrNull is not { } content)
        {
            return;
        }

        foreach (PreservedPayload payload in content)
        {
            if (payload.Element is { } element && element.Path.StartsWith(geometry, StringComparison.Ordinal) && element.Path.Length > geometry.Length && element.Path[geometry.Length] == '/')
            {
                _byPath ??= new Dictionary<string, List<PreservedPayload>>(StringComparer.Ordinal);
                if (!_byPath.TryGetValue(element.Path, out List<PreservedPayload>? payloads))
                {
                    _byPath.Add(element.Path, payloads = []);
                }

                payloads.Add(payload);
            }
        }
    }

    /// <summary>Gets a value indicating whether there is nothing to write, so that no path is needed.</summary>
    public bool IsEmpty => _byPath is null;

    /// <summary>Makes the path of the element at an index of a list.</summary>
    /// <param name="list">The path of the list.</param>
    /// <param name="element">The local name of the element.</param>
    /// <param name="index">The index among the elements that the model holds.</param>
    /// <returns>The path.</returns>
    public static string At(string list, string element, int index)
    {
        return string.Create(CultureInfo.InvariantCulture, $"{list}/{element}[{index}]");
    }

    /// <summary>Writes what was kept for the next guide of a list, in its start tag; a guide is known by its name.</summary>
    /// <param name="list">The path of the list.</param>
    /// <param name="name">The name of the guide.</param>
    public void WriteGuide(string list, string name)
    {
        if (!IsEmpty)
        {
            WriteLeaf(ValueElementContent.Key(list + "/gd", name, _seen));
        }
    }

    /// <summary>Writes the attributes that were kept for an element, in its start tag.</summary>
    /// <param name="path">The path of the element, or <see langword="null"/> for one that is not the element of the file.</param>
    public void WriteAttributes(string? path)
    {
        if (path is not null && _byPath is not null && _byPath.TryGetValue(path, out List<PreservedPayload>? payloads))
        {
            _services.WriteAttributes(payloads);
        }
    }

    /// <summary>Writes the children that were kept for an element at one position.</summary>
    /// <param name="path">The path of the element, or <see langword="null"/> for one that is not the element of the file.</param>
    /// <param name="position">The number of children of the model that were written into the element.</param>
    /// <param name="isLast"><see langword="true"/> behind the last child of the model.</param>
    public void WriteChildren(string? path, int position, bool isLast)
    {
        if (path is null || _byPath is null || !_byPath.TryGetValue(path, out List<PreservedPayload>? payloads))
        {
            return;
        }

        foreach (PreservedPayload payload in payloads)
        {
            if (payload.Kind != PreservedKind.Attribute && payload.Element is { } element && (element.Position == position || (isLast && element.Position > position)))
            {
                _services.WritePayload(payload);
            }
        }
    }

    /// <summary>Writes everything that was kept for an element without children of the model, in its start tag.</summary>
    /// <param name="path">The path of the element, or <see langword="null"/> for one that is not the element of the file.</param>
    public void WriteLeaf(string? path)
    {
        WriteAttributes(path);
        WriteChildren(path, 0, isLast: true);
    }
}

// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Xml;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Odf.Styles;
using PowerSharp.Formats.Odf.Values;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;
using PowerSharp.Shapes;

namespace PowerSharp.Formats.Odf.Slides;

/// <summary>A layer of the document (<c>draw:layer</c>).</summary>
/// <param name="Name">The name.</param>
/// <param name="IsHidden">Whether the layer is displayed nowhere (<c>draw:display</c> <c>none</c>).</param>
/// <param name="IsProtected">Whether the shapes of the layer are protected.</param>
internal readonly record struct OdfLayer(string Name, bool IsHidden, bool IsProtected);

/// <summary>
/// Maps the layers of a document onto its shapes (FR-ODP-092): the model has no layers, so a shape of a layer that is displayed nowhere is hidden, a shape of
/// a protected layer cannot be moved or resized, and every shape keeps the name of its layer as preserved data.
/// </summary>
internal sealed class LayerMapper
{
    private readonly OperationScope _scope;
    private readonly Dictionary<string, OdfLayer> _layers = new(StringComparer.Ordinal);

    /// <summary>Initializes the mapper.</summary>
    /// <param name="scope">The operation scope.</param>
    /// <exception cref="ArgumentNullException"><paramref name="scope"/> is <see langword="null"/>.</exception>
    public LayerMapper(OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        _scope = scope;
    }

    /// <summary>Gets the layers, by name.</summary>
    public IReadOnlyDictionary<string, OdfLayer> Layers => _layers;

    /// <summary>Reads a <c>draw:layer-set</c>.</summary>
    /// <param name="reader">The reader, on the start tag. It ends on the node after the element.</param>
    /// <param name="part">The part that holds the element.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public void ReadLayerSet(XmlReader reader, OdfPartContext part)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(part);
        DiagnosticLocation? location = part.Locate(reader);
        foreach (OdfStyleElement child in OdfStyleElement.Read(reader, _scope).Children)
        {
            if (!child.Is(OdfNamespace.Draw, "layer") || child.GetAttribute(OdfNamespace.Draw, "name") is not { Length: > 0 } name)
            {
                continue;
            }

            bool hidden = false;
            if (child.GetAttribute(OdfNamespace.Draw, "display") is { } display)
            {
                switch (display.Trim())
                {
                    case "none":
                        hidden = true;
                        break;
                    case "always" or "screen" or "printer":
                        break;
                    default:
                        OdfValueSupport.ReportInvalid(_scope, "draw:display", location);
                        break;
                }
            }

            _ = OdfBoolean.TryRead(child.GetAttribute(OdfNamespace.Draw, "protected"), _scope, "draw:protected", location, out bool isProtected);
            if (!_layers.TryAdd(name, new OdfLayer(name, hidden, isProtected)))
            {
                _scope.Diagnostics.Report(DiagnosticDescriptors.UnresolvedOrDuplicateReference, location, deduplicationKey: "odf.layer:" + name);
            }
        }
    }

    /// <summary>Applies the layer that a drawing element names to its shape. A name without a layer has no effect besides being kept.</summary>
    /// <param name="shape">The shape.</param>
    /// <param name="layer">The value of <c>draw:layer</c>, or <see langword="null"/>.</param>
    /// <param name="names">The memory that keeps the name.</param>
    /// <exception cref="ArgumentNullException"><paramref name="shape"/> or <paramref name="names"/> is <see langword="null"/>.</exception>
    public void Apply(Shape shape, string? layer, StyleNameMemory names)
    {
        ArgumentNullException.ThrowIfNull(shape);
        ArgumentNullException.ThrowIfNull(names);
        if (string.IsNullOrEmpty(layer))
        {
            return;
        }

        _ = names.Record(shape, OdfNamespace.Draw, "layer", layer);
        if (!_layers.TryGetValue(layer, out OdfLayer found))
        {
            return;
        }

        if (found.IsHidden)
        {
            shape.IsHidden = true;
        }

        if (found.IsProtected)
        {
            shape.Locks |= (ShapeLockFlags.Move | ShapeLockFlags.Resize) & shape.SupportedLocks;
        }
    }
}

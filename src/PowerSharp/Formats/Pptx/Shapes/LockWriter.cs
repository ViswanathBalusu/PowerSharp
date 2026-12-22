// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Shapes;

namespace PowerSharp.Formats.Pptx.Shapes;

/// <summary>
/// Writes the lock element of the kind-specific non-visual properties (<c>a:spLocks</c>, <c>a:grpSpLocks</c>, <c>a:graphicFrameLocks</c>, <c>a:cxnSpLocks</c>,
/// <c>a:picLocks</c>, <c>a14:cpLocks</c>), the counterpart of <see cref="LockReader"/> (spec 09 section 5.2, FR-SHP-040).
/// </summary>
/// <remarks>
/// The element is written when the shape has a lock or the file had the element (<see cref="NonVisualPreservation.HasLockElement"/>). Its attributes are in schema order:
/// <c>"1"</c> for a lock that is set, <c>"0"</c> for one that is not set but was declared, nothing otherwise. Kept attributes, children and extensions go back in order.
/// </remarks>
internal static class LockWriter
{
    /// <summary>Returns whether a shape needs its lock element.</summary>
    /// <param name="shape">The shape.</param>
    /// <param name="kept">What the read kept of the non-visual properties, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when the shape has a lock or the file had the element.</returns>
    public static bool IsNeeded(Shape shape, NonVisualPreservation? kept)
    {
        ArgumentNullException.ThrowIfNull(shape);
        return shape.Locks != ShapeLockFlags.None || kept is { HasLockElement: true };
    }

    /// <summary>Writes the lock element of a shape element.</summary>
    /// <param name="services">The services of the write.</param>
    /// <param name="kind">The kind of the shape element.</param>
    /// <param name="shape">The shape.</param>
    /// <param name="kept">What the read kept of the non-visual properties, or <see langword="null"/>.</param>
    /// <exception cref="ArgumentException"><paramref name="kind"/> has no lock element.</exception>
    public static void Write(ShapeWriteServices services, ShapeElementKind kind, Shape shape, NonVisualPreservation? kept)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(shape);
        if (!LockReader.TryGetElement(kind, out string? namespaceUri, out string? localName))
        {
            throw new ArgumentException("The element kind " + kind + " has no lock element.", nameof(kind));
        }

        string prefix = string.Equals(namespaceUri, PptxNames.DrawingMl, StringComparison.Ordinal) ? "a" : "a14";
        ReadOnlySpan<(string Name, ShapeLockFlags Flag)> attributes = LockReader.GetAttributes(kind);
        string[] names = new string[attributes.Length];
        for (int i = 0; i < attributes.Length; i++)
        {
            names[i] = attributes[i].Name;
        }

        PptxXmlWriter writer = services.Writer;
        writer.StartElement(prefix, localName!, new PptxAttributeOrder(names));
        ShapeLockFlags declared = kept?.DeclaredLockAttributes ?? ShapeLockFlags.None;

        // The picture that stands for a shape with math can only be selected and grouped, as in the files of PowerPoint.
        ShapeLockFlags locks = services.MathPicture is null ? shape.Locks : shape.Locks | ~(ShapeLockFlags.Grouping | ShapeLockFlags.Select);
        foreach ((string name, ShapeLockFlags flag) in attributes)
        {
            bool set = (locks & flag) != 0;
            if (set || (declared & flag) != 0)
            {
                writer.WriteBoolean(name, set);
            }
        }

        List<PreservedPayload> own = ShapeWriteServices.Resolve(shape, kept?.Locks);
        services.WriteAttributes(own);
        var children = new PreservedChildWriter(services, own);
        children.Finish();
        _ = services.WriteExtensions("a", namespaceUri!, localName!, shape, own, kept?.LocksExtensions);
        writer.EndElement();
    }
}

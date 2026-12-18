// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Immutable;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Shapes;

namespace PowerSharp.Formats.Pptx.Shapes;

/// <summary>A lock element that <see cref="LockReader"/> read.</summary>
/// <param name="Flags">The flags of the <c>no…</c> attributes that are true; <see cref="ShapeLockFlags.None"/> for an element that sets none.</param>
/// <param name="Preserved">
/// The payloads that the read recorded for the element: attributes that are not one of its kind and its children other than <c>a:extLst</c>, and the extensions of its list. They are also on the
/// shape, which owns them in the model; the writer must not write them a second time.
/// </param>
/// <param name="Extensions">The order of the extensions of the element's <c>a:extLst</c>, or <see langword="null"/> when the element had none.</param>
/// <param name="Declared">The flags of the <c>no…</c> attributes of the kind that the element declared, true or false, so that a writer puts back an explicit false (T09.02.07).</param>
internal readonly record struct LockRead(ShapeLockFlags Flags, ImmutableArray<PreservedPayload> Preserved, ExtensionListLayout? Extensions, ShapeLockFlags Declared = ShapeLockFlags.None);

/// <summary>
/// Reads the lock element of a shape kind, <c>a:spLocks</c>, <c>a:grpSpLocks</c>, <c>a:graphicFrameLocks</c>, <c>a:cxnSpLocks</c>, <c>a:picLocks</c> or <c>a14:cpLocks</c>, into
/// <see cref="ShapeLockFlags"/> (spec 09 section 5.3, SR-SHP-030 to SR-SHP-035, FR-SHP-040, FR-SHP-044).
/// </summary>
/// <remarks>
/// <para>
/// <b>Attributes.</b> Each <c>no…</c> attribute of the kind is an <c>xsd:boolean</c> that defaults to false; a true one sets its flag, a false or absent one does not. An attribute that the
/// element's kind does not have (<c>noUngrp</c> on <c>a:spLocks</c>, for example) is not a flag of the shape and is preserved with the other attributes that no mapper reads. A flag that the shape's
/// kind does not support is never set (<see cref="Shape.Locks"/> would reject it).
/// </para>
/// <para>
/// <b>Presence.</b> The element exists on read even when no flag is set. The model has no slot for that, so the reader of the non-visual properties keeps it as
/// <see cref="NonVisualPreservation.HasLockElement"/> for the writer to re-emit (FR-SHP-044, SR-SHP-036); the same holds for the extension list of the element.
/// </para>
/// </remarks>
internal static class LockReader
{
    /// <summary>The namespace of <c>a14:cpLocks</c> ([MS-ODRAWXML] 2.3.1.1).</summary>
    public const string A14Namespace = "http://schemas.microsoft.com/office/drawing/2010/main";

    private const string A = PptxNames.DrawingMl;

    private static readonly PptxElementHandlerTable s_noRows = new([]);

    private static readonly (string Name, ShapeLockFlags Flag)[] s_connectorSet =
    [
        ("noGrp", ShapeLockFlags.Grouping),
        ("noSelect", ShapeLockFlags.Select),
        ("noRot", ShapeLockFlags.Rotate),
        ("noChangeAspect", ShapeLockFlags.AspectRatio),
        ("noMove", ShapeLockFlags.Move),
        ("noResize", ShapeLockFlags.Resize),
        ("noEditPoints", ShapeLockFlags.EditPoints),
        ("noAdjustHandles", ShapeLockFlags.AdjustHandles),
        ("noChangeArrowheads", ShapeLockFlags.ChangeArrowheads),
        ("noChangeShapeType", ShapeLockFlags.ChangeShapeType),
    ];

    private static readonly (string Name, ShapeLockFlags Flag)[] s_shapeSet =
    [
        .. s_connectorSet,
        ("noTextEdit", ShapeLockFlags.EditText),
    ];

    private static readonly (string Name, ShapeLockFlags Flag)[] s_pictureSet =
    [
        .. s_connectorSet,
        ("noCrop", ShapeLockFlags.Crop),
    ];

    private static readonly (string Name, ShapeLockFlags Flag)[] s_groupSet =
    [
        ("noGrp", ShapeLockFlags.Grouping),
        ("noUngrp", ShapeLockFlags.Ungrouping),
        ("noSelect", ShapeLockFlags.Select),
        ("noRot", ShapeLockFlags.Rotate),
        ("noChangeAspect", ShapeLockFlags.AspectRatio),
        ("noMove", ShapeLockFlags.Move),
        ("noResize", ShapeLockFlags.Resize),
    ];

    private static readonly (string Name, ShapeLockFlags Flag)[] s_graphicFrameSet =
    [
        ("noGrp", ShapeLockFlags.Grouping),
        ("noDrilldown", ShapeLockFlags.Drilldown),
        ("noSelect", ShapeLockFlags.Select),
        ("noChangeAspect", ShapeLockFlags.AspectRatio),
        ("noMove", ShapeLockFlags.Move),
        ("noResize", ShapeLockFlags.Resize),
    ];

    /// <summary>Gets the namespace and local name of the lock element that an element kind holds.</summary>
    /// <param name="owner">The kind of the shape element.</param>
    /// <param name="namespaceUri">The namespace URI of the lock element, or <see langword="null"/> when the kind has none.</param>
    /// <param name="localName">The local name of the lock element, or <see langword="null"/> when the kind has none.</param>
    /// <returns><see langword="true"/> when the kind has a lock element.</returns>
    public static bool TryGetElement(ShapeElementKind owner, out string? namespaceUri, out string? localName)
    {
        switch (owner)
        {
            case ShapeElementKind.Sp:
                namespaceUri = A;
                localName = "spLocks";
                return true;
            case ShapeElementKind.GrpSp:
                namespaceUri = A;
                localName = "grpSpLocks";
                return true;
            case ShapeElementKind.GraphicFrame:
                namespaceUri = A;
                localName = "graphicFrameLocks";
                return true;
            case ShapeElementKind.CxnSp:
                namespaceUri = A;
                localName = "cxnSpLocks";
                return true;
            case ShapeElementKind.Pic:
                namespaceUri = A;
                localName = "picLocks";
                return true;
            case ShapeElementKind.ContentPart:
                namespaceUri = A14Namespace;
                localName = "cpLocks";
                return true;
            default:
                namespaceUri = null;
                localName = null;
                return false;
        }
    }

    /// <summary>Returns whether an element is the lock element of a kind.</summary>
    /// <param name="owner">The kind of the shape element.</param>
    /// <param name="namespaceUri">The namespace URI of the element.</param>
    /// <param name="localName">The local name of the element.</param>
    /// <returns><see langword="true"/> for <c>a:spLocks</c> under <see cref="ShapeElementKind.Sp"/>, and so on.</returns>
    public static bool IsLockElement(ShapeElementKind owner, string namespaceUri, string localName)
    {
        return TryGetElement(owner, out string? expectedNamespace, out string? expectedName)
            && string.Equals(namespaceUri, expectedNamespace, StringComparison.Ordinal)
            && string.Equals(localName, expectedName, StringComparison.Ordinal);
    }

    /// <summary>Gets the attributes of the lock element of a kind and the flag each one sets (SR-SHP-030 to SR-SHP-035).</summary>
    /// <param name="owner">The kind of the shape element.</param>
    /// <returns>The attribute names with their flags, in schema order; empty for a kind without a lock element.</returns>
    public static ReadOnlySpan<(string Name, ShapeLockFlags Flag)> GetAttributes(ShapeElementKind owner)
    {
        return owner switch
        {
            ShapeElementKind.Sp => s_shapeSet,
            ShapeElementKind.GrpSp => s_groupSet,
            ShapeElementKind.GraphicFrame => s_graphicFrameSet,
            ShapeElementKind.CxnSp or ShapeElementKind.ContentPart => s_connectorSet,
            ShapeElementKind.Pic => s_pictureSet,
            _ => default,
        };
    }

    /// <summary>
    /// Reads the lock element that the reader is on, sets <see cref="Shape.Locks"/> to its flags, and keeps what the element has beyond them with the recorder of
    /// <paramref name="services"/> (FR-SHP-028, SR-SHP-026).
    /// </summary>
    /// <param name="services">The services of the shape-tree read.</param>
    /// <param name="reader">The reader, on the start tag of the lock element. On return it is on the end tag of the element, or on its start tag when it is empty.</param>
    /// <param name="owner">The kind of the shape element that holds the lock element.</param>
    /// <param name="shape">The shape; the current frame of the recorder targets it.</param>
    /// <returns>The flags and what was kept.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The reader is not on an element, or <paramref name="owner"/> has no lock element.</exception>
    public static LockRead Read(ShapeReadServices services, PptxPartReader reader, ShapeElementKind owner, Shape shape)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(shape);
        if (!TryGetElement(owner, out _, out _))
        {
            throw new ArgumentException("The element kind has no lock element.", nameof(owner));
        }

        _ = reader.MoveToElement();
        string elementNamespace = reader.NamespaceURI;
        string elementName = reader.LocalName;
        ShapeLockFlags flags = ReadFlags(services.Context, reader, owner);
        ShapeLockFlags declared = ShapeLockFlags.None;
        foreach ((string name, ShapeLockFlags flag) in GetAttributes(owner))
        {
            if (reader.GetAttribute(name) is not null)
            {
                declared |= flag;
            }
        }

        PreservedXmlRecorder recorder = services.Recorder;
        PreservedContent content = shape.Preserved;
        int before = content.Count;
        var tracker = new ShapeChildTracker();
        ExtensionListLayout? layout = null;
        using (recorder.Enter(shape, tracker.KnownBefore))
        {
            _ = recorder.RecordUnknownAttributes((namespaceUri, name) => IsKnownAttribute(owner, namespaceUri, name));
            _ = s_noRows.ReadChildren(
                services.Context,
                reader,
                PartKind.Unknown,
                shape,
                (in PptxUnhandledChild child, PptxPartReader childReader) =>
                {
                    bool known = false;
                    if (layout is null
                        && string.Equals(child.Namespace, A, StringComparison.Ordinal)
                        && string.Equals(child.LocalName, PptxNames.ExtLst, StringComparison.Ordinal))
                    {
                        layout = ExtensionListHandler.Default.Read(services.Context, childReader, recorder, elementNamespace, elementName, shape);
                        known = true;
                    }
                    else
                    {
                        services.Unhandled(in child, childReader);
                    }

                    tracker.Add(known);
                });
        }

        shape.Locks = flags & shape.SupportedLocks;
        return new LockRead(flags, NonVisualPropertiesReader.PayloadsSince(content, before), layout, declared);
    }

    /// <summary>Maps the <c>no…</c> attributes of the lock element that the reader is on to flags, without touching a shape or the recorder.</summary>
    /// <param name="context">The read context of the load.</param>
    /// <param name="reader">The reader, on the start tag of the lock element.</param>
    /// <param name="owner">The kind of the shape element that holds the lock element.</param>
    /// <returns>The flags of the attributes that are true.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="context"/> or <paramref name="reader"/> is <see langword="null"/>.</exception>
    public static ShapeLockFlags ReadFlags(PptxReadContext context, PptxPartReader reader, ShapeElementKind owner)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(reader);
        var values = new PptxValueReader(context, reader);
        ShapeLockFlags flags = ShapeLockFlags.None;
        foreach ((string name, ShapeLockFlags flag) in GetAttributes(owner))
        {
            if (values.TryReadBoolean(name, out bool value) && value)
            {
                flags |= flag;
            }
        }

        return flags;
    }

    private static bool IsKnownAttribute(ShapeElementKind owner, string namespaceUri, string name)
    {
        if (namespaceUri.Length != 0)
        {
            return false;
        }

        foreach ((string known, ShapeLockFlags _) in GetAttributes(owner))
        {
            if (string.Equals(known, name, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }
}

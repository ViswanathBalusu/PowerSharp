// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Shapes;

// The lock flags of a shape and the flags each kind supports (spec 09 section 5.3, T09.01.06, IR-SHP-005, FR-SHP-041,
// FR-SHP-045). Reading and writing the lock elements is the work of the format tasks (FR-SHP-040).
public abstract partial class Shape
{
    // The attributes shared by a:cxnSpLocks, a:picLocks and a14:cpLocks (SR-SHP-033).
    private const ShapeLockFlags ConnectorLocks =
        ShapeLockFlags.Grouping | ShapeLockFlags.Select | ShapeLockFlags.Rotate | ShapeLockFlags.AspectRatio
        | ShapeLockFlags.Move | ShapeLockFlags.Resize | ShapeLockFlags.EditPoints | ShapeLockFlags.AdjustHandles
        | ShapeLockFlags.ChangeArrowheads | ShapeLockFlags.ChangeShapeType;

    private ShapeLockFlags _locks;

    /// <summary>
    /// Gets or sets the locks of the shape: the <c>no…</c> attributes of the lock element of its kind (<c>a:spLocks</c>,
    /// <c>a:grpSpLocks</c>, <c>a:graphicFrameLocks</c>, <c>a:cxnSpLocks</c>, <c>a:picLocks</c> or <c>a14:cpLocks</c>;
    /// FR-SHP-040). <see cref="ShapeLockFlags.None"/> means no lock. Only flags of <see cref="SupportedLocks"/> can be set.
    /// </summary>
    /// <remarks>
    /// Locks are user-interface hints, as in PowerPoint: no member of the typed API consults them (FR-SHP-041). Operations
    /// of the agent interface enforce them by default (FR-SHP-042).
    /// </remarks>
    /// <exception cref="ArgumentException">
    /// The value has a flag that <see cref="SupportedLocks"/> does not include; the message names the flag. Nothing changes.
    /// </exception>
    public ShapeLockFlags Locks
    {
        get => _locks;
        set
        {
            if (_locks == value)
            {
                return;
            }

            ShapeLockFlags unsupported = value & ~SupportedLocks;
            if (unsupported != ShapeLockFlags.None)
            {
                throw new ArgumentException(
                    "The lock flag " + unsupported.ToString() + " is not supported by a shape of kind " + Kind.ToString()
                    + "; it supports " + SupportedLocks.ToString() + ".",
                    nameof(value));
            }

            ModelProperty.WillSet(this, ref _locks);
            _locks = value;
            OnChanged(ChangeKind.Property);
        }
    }

    /// <summary>
    /// Gets the lock flags the kind of this shape supports, that is, the attributes of its lock element (SR-SHP-030..035,
    /// IR-SHP-005): auto shapes and text boxes the <c>a:spLocks</c> set, groups the <c>a:grpSpLocks</c> set, graphic frames
    /// the <c>a:graphicFrameLocks</c> set, connectors the <c>a:cxnSpLocks</c> set, picture and media frames the
    /// <c>a:picLocks</c> set (the connector set plus <see cref="ShapeLockFlags.Crop"/>, which no other kind supports,
    /// FR-SHP-045) and content parts the <c>a14:cpLocks</c> set. An unrecognized element supports none.
    /// </summary>
    public ShapeLockFlags SupportedLocks => GetSupportedLocks(Kind);

    /// <summary>Gets the lock flags that shapes of a kind support (SR-SHP-030..035).</summary>
    /// <param name="kind">The kind.</param>
    /// <returns>The supported flags; <see cref="ShapeLockFlags.None"/> for a kind without a lock element.</returns>
    internal static ShapeLockFlags GetSupportedLocks(ShapeKind kind)
    {
        return kind switch
        {
            // a:spLocks
            ShapeKind.AutoShape or ShapeKind.TextBox =>
                ShapeLockFlags.Grouping | ShapeLockFlags.Select | ShapeLockFlags.Rotate | ShapeLockFlags.AspectRatio
                | ShapeLockFlags.Move | ShapeLockFlags.Resize | ShapeLockFlags.EditPoints | ShapeLockFlags.AdjustHandles
                | ShapeLockFlags.ChangeArrowheads | ShapeLockFlags.ChangeShapeType | ShapeLockFlags.EditText,

            // a:grpSpLocks
            ShapeKind.Group =>
                ShapeLockFlags.Grouping | ShapeLockFlags.Ungrouping | ShapeLockFlags.Select | ShapeLockFlags.Rotate
                | ShapeLockFlags.AspectRatio | ShapeLockFlags.Move | ShapeLockFlags.Resize,

            // a:cxnSpLocks
            ShapeKind.Connector => ConnectorLocks,

            // a:picLocks: pictures and the media frames derived from them (audio, video, camera feed)
            ShapeKind.Picture or ShapeKind.Audio or ShapeKind.Video or ShapeKind.CameraFeed =>
                ConnectorLocks | ShapeLockFlags.Crop,

            // a:graphicFrameLocks
            ShapeKind.Table or ShapeKind.Chart or ShapeKind.SmartArt or ShapeKind.OleObject or ShapeKind.LegacyDiagram
                or ShapeKind.SlideZoom or ShapeKind.SectionZoom or ShapeKind.SummaryZoom or ShapeKind.Model3D
                or ShapeKind.UnknownGraphicFrame =>
                ShapeLockFlags.Grouping | ShapeLockFlags.Drilldown | ShapeLockFlags.Select | ShapeLockFlags.AspectRatio
                | ShapeLockFlags.Move | ShapeLockFlags.Resize,

            // a14:cpLocks
            ShapeKind.Ink or ShapeKind.InkActions or ShapeKind.UnknownContentPart => ConnectorLocks,

            _ => ShapeLockFlags.None,
        };
    }
}

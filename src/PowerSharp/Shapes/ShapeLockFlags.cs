// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Shapes;

#pragma warning disable CA1711 // The name is the one of spec 09 section 3.4 and IR-SHP-005; the type is a [Flags] enum, so the suffix is accurate.

/// <summary>
/// The user-interface locks of a shape: the union of the <c>no…</c> attributes of the lock elements of ECMA-376 Part 1
/// section 20.1.2.2 and of <c>a14:cpLocks</c> (spec 09 section 5.3, IR-SHP-005, SR-SHP-030..035). A set flag means the
/// attribute is true, that is, the action is locked. <see cref="None"/> means no lock.
/// </summary>
/// <remarks>
/// <para>
/// Each shape kind supports a subset, reported by <see cref="Shape.SupportedLocks"/>: <c>a:spLocks</c> for auto shapes and
/// text boxes, <c>a:grpSpLocks</c> for groups, <c>a:graphicFrameLocks</c> for graphic frames, <c>a:cxnSpLocks</c> for
/// connectors, <c>a:picLocks</c> for picture and media frames and <c>a14:cpLocks</c> for content parts.
/// </para>
/// <para>
/// Locks are hints for user interfaces, as in PowerPoint. The typed API of this library never consults them (FR-SHP-041);
/// operations of the agent interface enforce them by default (FR-SHP-042). The values are stable: they appear in
/// diagnostics, in the JSON of agent views and in test expectations.
/// </para>
/// </remarks>
[Flags]
public enum ShapeLockFlags
{
    /// <summary>No lock.</summary>
    None = 0,

    /// <summary>The shape cannot be grouped (<c>noGrp</c>).</summary>
    Grouping = 1 << 0,

    /// <summary>The group cannot be ungrouped (<c>noUngrp</c>; groups only).</summary>
    Ungrouping = 1 << 1,

    /// <summary>The shape cannot be selected (<c>noSelect</c>).</summary>
    Select = 1 << 2,

    /// <summary>The shape cannot be rotated (<c>noRot</c>).</summary>
    Rotate = 1 << 3,

    /// <summary>The aspect ratio cannot be changed (<c>noChangeAspect</c>).</summary>
    AspectRatio = 1 << 4,

    /// <summary>The shape cannot be moved (<c>noMove</c>).</summary>
    Move = 1 << 5,

    /// <summary>The shape cannot be resized (<c>noResize</c>).</summary>
    Resize = 1 << 6,

    /// <summary>The points of the geometry cannot be edited (<c>noEditPoints</c>).</summary>
    EditPoints = 1 << 7,

    /// <summary>The adjust handles cannot be used (<c>noAdjustHandles</c>).</summary>
    AdjustHandles = 1 << 8,

    /// <summary>The arrowheads cannot be changed (<c>noChangeArrowheads</c>).</summary>
    ChangeArrowheads = 1 << 9,

    /// <summary>The preset shape cannot be changed (<c>noChangeShapeType</c>).</summary>
    ChangeShapeType = 1 << 10,

    /// <summary>The text cannot be edited (<c>noTextEdit</c>; auto shapes and text boxes only).</summary>
    EditText = 1 << 11,

    /// <summary>The content cannot be drilled into (<c>noDrilldown</c>; graphic frames only).</summary>
    Drilldown = 1 << 12,

    /// <summary>The picture cannot be cropped (<c>noCrop</c>; picture frames and the media frames derived from them only).</summary>
    Crop = 1 << 13,
}
#pragma warning restore CA1711

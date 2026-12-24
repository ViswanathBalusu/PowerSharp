// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Collections.Immutable;
using PowerSharp.Objects;
using PowerSharp.Pictures;
using PowerSharp.Shapes;

namespace PowerSharp.Security;

/// <summary>The risk flags of one OLE object.</summary>
public sealed class OleObjectRisk
{
    internal OleObjectRisk(OleObjectFrame frame, OleRiskFlags flags)
    {
        Frame = frame;
        Flags = flags;
    }

    /// <summary>Gets the frame of the object.</summary>
    public OleObjectFrame Frame { get; }

    /// <summary>Gets what was found.</summary>
    public OleRiskFlags Flags { get; }
}

/// <summary>
/// The OLE objects of a presentation with their risk flags, at the time <see cref="SecuritySettings.GetRiskSummary"/> was called (FR-SEC-213). It is a list of
/// facts and no verdict: an object without flags is not thereby safe, and macros, controls and links of other shapes are not part of it.
/// </summary>
public sealed class SecurityRiskSummary
{
    private SecurityRiskSummary(ImmutableArray<OleObjectRisk> objects, OleRiskFlags flags)
    {
        Objects = objects;
        Flags = flags;
    }

    /// <summary>Gets every OLE object, embedded and linked, on the slides, notes, layouts and masters and in their groups, in document order.</summary>
    public IReadOnlyList<OleObjectRisk> Objects { get; }

    /// <summary>Gets the flags of all objects together.</summary>
    public OleRiskFlags Flags { get; }

    internal static SecurityRiskSummary Create(Presentation presentation)
    {
        ImmutableArray<OleObjectRisk>.Builder objects = ImmutableArray.CreateBuilder<OleObjectRisk>();
        OleRiskFlags all = OleRiskFlags.None;

        // An explicit stack: the depth of nested groups is the file's choice.
        var pending = new Stack<Shape>();
        foreach (SlideBase page in ImageUsageTracker.EnumeratePages(presentation))
        {
            Push(page.Shapes.Shapes);
            while (pending.TryPop(out Shape? shape))
            {
                if (shape is GroupShape group)
                {
                    Push(group.Shapes);
                }
                else if (shape is OleObjectFrame frame)
                {
                    OleRiskFlags flags = frame.RiskFlagsForReading;
                    all |= flags;
                    objects.Add(new OleObjectRisk(frame, flags));
                }
            }
        }

        return new SecurityRiskSummary(objects.ToImmutable(), all);

        void Push(IReadOnlyList<Shape> shapes)
        {
            for (int i = shapes.Count - 1; i >= 0; i--)
            {
                pending.Push(shapes[i]);
            }
        }
    }
}

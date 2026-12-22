// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats.InkML;
using PowerSharp.Formats.Pptx.Objects;
using PowerSharp.Shapes;

namespace PowerSharp.Objects;

// Cloning (spec 09 section 6.15, FR-SHP-253, T09.08.06).
public sealed partial class InkShape
{
    /// <summary>
    /// Creates a detached shape with the same ink. It gets an ink part of its own (<see cref="IsNewPart"/>), so that an edit of one shape does not change the other; what the part of this shape held beside the
    /// traces is written to it too. The traces and brushes are immutable and shared.
    /// </summary>
    /// <returns>The shape, without the properties that every shape has.</returns>
    internal InkShape CloneInk()
    {
        return new InkShape(new PartReference(NewRelationshipId, InkMLWriter.RelationshipType, NewPartName, InkContentPartMapping.InkMlContentType))
        {
            IsNewPart = true,
            _traces = _traces,
            _brushes = _brushes,
            _origins = _origins,
            _source = _source,
            _tracesAsRead = _tracesAsRead,
            _frame = _frame,
        };
    }
}

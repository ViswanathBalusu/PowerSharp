// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Immutable;

namespace PowerSharp.Formats.Pptx.Preservation;

/// <summary>
/// Where an <c>mc:AlternateContent</c> block or an element that markup compatibility left out stood in its part, beyond what its <see cref="PreservedAnchor"/> says: the recorder
/// keeps it with the payload (<see cref="PreservedMceContext.Placement"/>) and the writer of the part uses it to write a block and the content of its selected branch once
/// (<see cref="BranchTrackingXmlWriter"/>, spec 21 section 6.3).
/// </summary>
/// <remarks>
/// The anchor counts the known children of the element that the model node of the recorder's frame stands for. A mapper may read a descendant of that element without a frame of its
/// own (a gradient stop list inside run properties, for example); <see cref="Path"/> then leads from the element of the frame to the parent of the payload.
/// <para>
/// An attribute in an ignored namespace has a placement when it sits on such a descendant: <see cref="Path"/> then ends with the element that carries it, and the writer puts it on the element
/// at the same place (<see cref="BranchTrackingXmlWriter.PlaceAttribute"/>).
/// </para>
/// </remarks>
internal sealed class PreservedPlacement
{
    /// <summary>Gets the elements from the one that the frame was entered for to the parent of the payload, the parent last.</summary>
    public required ImmutableArray<ElementStep> Path { get; init; }

    /// <summary>Gets the number of elements of the processed view in the parent in front of the payload.</summary>
    public required int ChildIndex { get; init; }

    /// <summary>Gets the number of elements of the processed view in the parent, complete once the parent has been read.</summary>
    public required ElementTally Siblings { get; init; }

    /// <summary>Gets a value indicating whether the payload is an element that markup compatibility left out of the processed view, so that it is not one of its elements.</summary>
    public bool IsIgnored { get; init; }

    /// <summary>Gets the parent of the payload.</summary>
    public ElementStep Parent => Path[^1];
}

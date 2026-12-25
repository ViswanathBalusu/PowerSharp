// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Objects;
using PowerSharp.Shapes;

namespace PowerSharp.Rendering.Animation;

/// <summary>Morph between the frames of 3D models (FR-ANI-577): the frames move and their pictures cross-fade; the model itself is not turned.</summary>
internal static class MorphModel3D
{
    /// <summary>Tells whether the view of a model changes between two matched frames, which the frames only approximate.</summary>
    internal static bool IsTurned(Shape outgoing, Shape incoming)
    {
        return outgoing is Model3DFrame from && incoming is Model3DFrame to && !Equals(from.View, to.View);
    }
}

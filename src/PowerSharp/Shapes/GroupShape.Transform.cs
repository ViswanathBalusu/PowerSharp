// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Shapes;

// The declared transform of a group with its child space (spec 09 sections 3.4 and 5.4, SR-SHP-041).
public sealed partial class GroupShape
{
    private DeclaredGroupTransform? _groupTransform;

    /// <summary>
    /// Gets or sets the transform that the group declares (<c>a:xfrm</c> of <c>p:grpSpPr</c>), or <see langword="null"/> when it declares none. It is
    /// the one place where the transform of a group is kept, as <see cref="Shape.DeclaredTransform"/> is for every other kind. Setting another
    /// value is one mutation of the presentation.
    /// </summary>
    internal DeclaredGroupTransform? DeclaredGroupTransform
    {
        get => _groupTransform;
        set => ModelProperty.Set(this, ref _groupTransform, value);
    }
}

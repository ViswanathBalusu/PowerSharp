// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Binding.Expressions;
using PowerSharp.Shapes;

namespace PowerSharp.Binding;

/// <summary>Removes the shapes whose condition is false (FR-ENH-043): <c>bind:if=path</c> or <c>bind:if=!path</c> in the name or the alternative text, also inside of groups.</summary>
internal static class ShapeConditionals
{
    /// <summary>Applies the conditions of a shape.</summary>
    /// <param name="shape">The shape.</param>
    /// <param name="markers">Its markers.</param>
    /// <param name="scope">The scope.</param>
    /// <param name="session">The binding.</param>
    /// <returns>Whether the shape is still there.</returns>
    public static bool Apply(Shape shape, BindingMarkers markers, BindingScope scope, BindingSession session)
    {
        if (markers.Holds(scope, session))
        {
            return true;
        }

        session.Remove(shape);
        return false;
    }
}

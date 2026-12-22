// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Equations;
using PowerSharp.Graphics.Building;

namespace PowerSharp.Rendering.Equations;

/// <summary>The renderer of equations that sessions use unless they name another (chapter 19 section 7.2, FR-MTH-210).</summary>
internal sealed class MathInlineRenderer : IInlineMathRenderer
{
    /// <summary>Gets the renderer.</summary>
    public static MathInlineRenderer Instance { get; } = new();

    private MathInlineRenderer()
    {
    }

    /// <inheritdoc/>
    public bool CanRender(MathContent math)
    {
        ArgumentNullException.ThrowIfNull(math);
        return true;
    }

    /// <inheritdoc/>
    public void Render(MathContent math, SceneContext context, DisplayListBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(math);
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(builder);
        if (context.Equation is { } equation)
        {
            MathSceneBuilder.Draw(equation);
        }
    }
}

// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Formatting;
using PowerSharp.Shapes;

namespace PowerSharp.Formatting
{
    /// <summary>Lists, for every effective property of a shape, each level of its chain with the value there (FR-FMT-211).</summary>
    /// <remarks>Maps to the DrawingML formatting whose resolved values it gives (<c>p:spPr</c>, <c>p:style</c> and the theme format scheme) (ECMA-376 Part 1, DrawingML and PresentationML).</remarks>
    internal static class FormatExplanation
    {
        internal static IReadOnlyList<EffectiveExplanation> Of(FormatQuery query)
        {
            ShapeFormatProperty[] properties = Enum.GetValues<ShapeFormatProperty>();
            var list = new EffectiveExplanation[properties.Length];
            for (int i = 0; i < properties.Length; i++)
            {
                list[i] = FormatResolver.Explain(query, properties[i]);
            }

            return list;
        }

        // A value that does not come from the chain (the fill of a group, the page background) takes the place of what the chain found.
        internal static EffectiveExplanation Override<T>(EffectiveExplanation chain, EffectiveValue<T> effective)
        {
            var steps = new EffectiveExplanationStep[chain.Steps.Count + 1];
            for (int i = 0; i < chain.Steps.Count; i++)
            {
                EffectiveExplanationStep step = chain.Steps[i];
                steps[i] = new EffectiveExplanationStep(step.Level, step.Node, step.State, step.Value, false);
            }

            steps[^1] = new EffectiveExplanationStep(effective.Source, effective.SourceNode, EffectiveStepState.Declared, effective.Value, true);
            return new EffectiveExplanation(chain.Property, steps, steps.Length - 1);
        }
    }
}

namespace PowerSharp.Shapes
{
    public abstract partial class Shape
    {
        /// <summary>
        /// Explains the effective formatting of this shape: one entry per property (the fill, the ten line members, the effects, the scene and the shape 3D), each listing every level of its
        /// chain with the value there (FR-FMT-211).
        /// </summary>
        /// <param name="page">The page the shape is shown on, or <see langword="null"/> for the one that holds it.</param>
        /// <returns>The explanations.</returns>
        /// <remarks>Part of the mapping of the DrawingML formatting whose resolved values it gives (<c>p:spPr</c>, <c>p:style</c> and the theme format scheme) (ECMA-376 Part 1).</remarks>
        public IReadOnlyList<EffectiveExplanation> GetEffectiveFormatExplained(SlideBase? page = null)
        {
            return FormatExplanation.Of(FormatQuery.Of(this, page));
        }
    }
}

namespace PowerSharp.Formatting
{
    public sealed partial class ShapeFormat
    {
        /// <summary>Explains the effective formatting, as <see cref="Shape.GetEffectiveFormatExplained"/> does for the shape that owns it.</summary>
        /// <returns>The explanations.</returns>
        /// <remarks>Part of the mapping of the fill, line, effect and 3D children of <c>p:spPr</c> (ECMA-376 Part 1).</remarks>
        public IReadOnlyList<EffectiveExplanation> GetEffectiveExplained()
        {
            return Parent is Shape shape ? shape.GetEffectiveFormatExplained() : FormatExplanation.Of(FormatQuery.Of(this));
        }
    }

    public sealed partial class GroupFormat
    {
        /// <summary>Explains the effective formatting, as <see cref="Shape.GetEffectiveFormatExplained"/> does for the group that owns it.</summary>
        /// <returns>The explanations.</returns>
        /// <remarks>Part of the mapping of <c>p:grpSpPr</c> (ECMA-376 Part 1).</remarks>
        public IReadOnlyList<EffectiveExplanation> GetEffectiveExplained()
        {
            return Parent is Shape shape ? shape.GetEffectiveFormatExplained() : FormatExplanation.Of(FormatQuery.Of(this));
        }
    }
}

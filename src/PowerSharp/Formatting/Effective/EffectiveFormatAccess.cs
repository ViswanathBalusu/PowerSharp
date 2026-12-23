// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Shapes;

namespace PowerSharp.Shapes
{
    /// <content>The effective formatting.</content>
    public abstract partial class Shape
    {
        /// <summary>
        /// Gets the formatting of the shape after inheritance (spec 10 section 6.1, FR-FMT-200). The read changes nothing in the presentation.
        /// </summary>
        /// <param name="page">
        /// The page that the shape is drawn on, whose theme supplies the style entries and the background; <see langword="null"/> for the page that holds the shape.
        /// A shape of a layout or master is drawn with the theme of the slide.
        /// </param>
        /// <returns>An immutable snapshot.</returns>
        /// <remarks>Part of the mapping of the DrawingML formatting whose resolved values it gives (<c>p:spPr</c>, <c>p:style</c> and the theme format scheme) (ECMA-376 Part 1).</remarks>
        public EffectiveShapeFormat GetEffectiveFormat(SlideBase? page = null)
        {
            return FormatCache.Get(this, page);
        }
    }
}

namespace PowerSharp
{
    /// <content>The effective background.</content>
    public abstract partial class SlideBase
    {
        /// <summary>Gets the background of the page after inheritance (spec 10 section 6.16, FR-FMT-073). The read changes nothing in the presentation.</summary>
        /// <returns>An immutable snapshot. A background of the layout or master takes its theme from this page.</returns>
        /// <remarks>Part of the mapping of the DrawingML formatting whose resolved values it gives (<c>p:spPr</c>, <c>p:style</c> and the theme format scheme) (ECMA-376 Part 1).</remarks>
        public EffectiveBackground GetEffectiveBackground()
        {
            return FormatCache.Get(this);
        }
    }
}

namespace PowerSharp.Formatting
{
    /// <content>The effective values.</content>
    public sealed partial class ShapeFormat
    {
        /// <summary>Gets the effective formatting of the shape that owns this formatting.</summary>
        /// <returns>An immutable snapshot; formatting that no shape owns resolves from its declared values and the defaults.</returns>
        /// <remarks>Part of the mapping of the fill, line, effect and 3D children of <c>p:spPr</c> (ECMA-376 Part 1).</remarks>
        public EffectiveShapeFormat GetEffective()
        {
            return Parent is Shape shape ? shape.GetEffectiveFormat() : FormatResolver.Resolve(FormatQuery.Of(this));
        }
    }

    /// <content>The effective values.</content>
    public sealed partial class GroupFormat
    {
        /// <summary>Gets the effective formatting of the group.</summary>
        /// <returns>An immutable snapshot; a group has no line and no shape 3D.</returns>
        /// <remarks>Part of the mapping of <c>p:grpSpPr</c> (ECMA-376 Part 1).</remarks>
        public EffectiveShapeFormat GetEffective()
        {
            return Parent is Shape shape ? shape.GetEffectiveFormat() : FormatResolver.Resolve(FormatQuery.Of(this));
        }
    }

    /// <content>The effective values.</content>
    public sealed partial class SlideBackground
    {
        /// <summary>Gets the effective background of the page that owns this background.</summary>
        /// <returns>An immutable snapshot.</returns>
        /// <remarks>Part of the mapping of <c>p:bg</c> (ECMA-376 Part 1).</remarks>
        public EffectiveBackground GetEffective()
        {
            return FormatCache.Get((SlideBase)Parent!);
        }
    }
}

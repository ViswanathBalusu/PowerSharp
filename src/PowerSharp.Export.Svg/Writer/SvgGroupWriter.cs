// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Numerics;
using PowerSharp.Graphics.Paths;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Export.Svg.Writer;

/// <summary>
/// Writes the groups of the transform and clip scopes of a display list (spec 29 FR-SVG-022, FR-SVG-023, SR-SVG-001, SR-SVG-002): <c>&lt;g transform="matrix(…)"&gt;</c>
/// for transforms, folded when nothing separates them, and <c>&lt;g clip-path="url(#cpN)"&gt;</c> for clips, with the clip paths defined once per document.
/// </summary>
/// <remarks>
/// <para>
/// <b>Transforms.</b> <see cref="PushTransform"/> writes nothing. The group is written when something is about to be written inside it (<see cref="Flush"/>, which every
/// writer of content calls first): the transforms that were pushed and not yet written become <em>one</em> group, whose matrix is their product (a point goes through the
/// innermost matrix first, so the product of pushes <c>A</c>, then <c>B</c> is <c>B × A</c>, in the row-vector convention of the display list). A scope in which nothing is
/// written writes nothing, and so does a product that is written as the identity: a group <c>matrix(1 0 0 1 0 0)</c> changes nothing and costs bytes. Entries have six
/// fractional digits (FR-SVG-018, SR-SVG-001): <c>matrix(m11 m12 m21 m22 m31 m32)</c>, which is <c>matrix(a b c d e f)</c> of SVG. The product is formed in double precision from the
/// single-precision entries and rounded once, when it is written.
/// </para>
/// <para>
/// <b>Folding and closing.</b> When <see cref="PopTransform"/> closes a transform that is part of a folded group, the group is ended, since the content that follows lies
/// in the space of the transforms that remain; those are written again, as a group of their own, only if something is written inside them. Every pushed transform
/// therefore appears in the output exactly as far as it is in effect, and a pair of pushes with content between them is one group, with content between the pops, two.
/// </para>
/// <para>
/// <b>Clips.</b> <see cref="StartClip"/> defines <c>&lt;clipPath clipPathUnits="userSpaceOnUse"&gt;</c> holding the path (<c>&lt;rect&gt;</c> for a closed axis-aligned rectangle, as FR-SVG-020
/// says, otherwise <c>&lt;path&gt;</c>) with <c>clip-rule</c> set to <c>nonzero</c> or <c>evenodd</c> (SR-SVG-002 writes the rule for every clip, where the fill rule of a fill is left out
/// when it is the default), and opens <c>&lt;g clip-path="url(#cpN)"&gt;</c>. Equal clip paths are defined once and share one ID (FR-SVG-032, <see cref="SvgDefinitions"/>). The clip path is in the
/// user space of the group that references it, which is the current space, because the transforms are written first. A clip whose edge is not antialiased
/// (<c>antialias</c> false in the display list) gets <c>shape-rendering="crispEdges"</c> on its shape, the nearest thing SVG has to pixel-center sampling. An empty path is a clip
/// path without shapes, which clips everything away, as an empty clip does in the display list. The glyph clip of FR-SVG-023 is a clip with the outline of the glyph run as path
/// (see <see cref="PowerSharp.Graphics.Text.GlyphRunGeometry.GetOutline(PowerSharp.Graphics.Text.GlyphRun)"/>) and the nonzero rule.
/// </para>
/// <para>The writer is not thread-safe; one page is written by one thread.</para>
/// </remarks>
internal sealed class SvgGroupWriter
{
    /// <summary>The name of the attribute of the transform of a group.</summary>
    public const string TransformAttribute = "transform";

    /// <summary>The name of the attribute that makes a group reference a clip path.</summary>
    public const string ClipPathAttribute = "clip-path";

    private const string IdentityMatrix = "matrix(1 0 0 1 0 0)";

    private readonly SvgPageBuffer _buffer;
    private readonly SvgDefinitions _definitions;

    // The matrices of the open transform scopes, outermost first, and the product of each with all those below it.
    private readonly List<Matrix3x2> _transforms = [];
    private readonly List<Matrix3x2> _products = [];

    // The groups that are open for the transforms, in order. Group k covers the transforms from the end of group k-1 up to its End (exclusive); the transforms from the
    // end of the last group on are pending: pushed, and not written yet.
    private readonly List<FoldedGroup> _groups = [];

    /// <summary>Creates a writer.</summary>
    /// <param name="buffer">The buffer that receives the markup of the page body.</param>
    /// <param name="definitions">The definitions of the document, which receive the clip paths.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public SvgGroupWriter(SvgPageBuffer buffer, SvgDefinitions definitions)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        ArgumentNullException.ThrowIfNull(definitions);
        _buffer = buffer;
        _definitions = definitions;
    }

    /// <summary>Gets the number of transform scopes that are open.</summary>
    public int TransformDepth => _transforms.Count;

    /// <summary>Gets the number of transform scopes that are open and not written yet.</summary>
    public int PendingTransformCount => _transforms.Count - (_groups.Count == 0 ? 0 : _groups[^1].End);

    /// <summary>Gets the transform from the current space to the page: the product of the open transform scopes, written or not; the identity when there are none.</summary>
    public Matrix3x2 CurrentTransform => _products.Count == 0 ? Matrix3x2.Identity : _products[^1];

    /// <summary>Opens a transform scope. Nothing is written until something is written inside it.</summary>
    /// <param name="transform">The matrix that pre-multiplies the current transform; finite.</param>
    /// <exception cref="ArgumentOutOfRangeException">An entry of <paramref name="transform"/> is not finite.</exception>
    public void PushTransform(Matrix3x2 transform)
    {
        if (!(float.IsFinite(transform.M11) && float.IsFinite(transform.M12) && float.IsFinite(transform.M21)
            && float.IsFinite(transform.M22) && float.IsFinite(transform.M31) && float.IsFinite(transform.M32)))
        {
            throw new ArgumentOutOfRangeException(nameof(transform), "A transform has finite entries.");
        }

        _transforms.Add(transform);
        _products.Add(_products.Count == 0 ? transform : Matrix3x2.Multiply(transform, _products[^1]));
    }

    /// <summary>Closes the innermost transform scope, ending the group that it is part of when it has been written.</summary>
    /// <exception cref="InvalidOperationException">No transform scope is open.</exception>
    public void PopTransform()
    {
        if (_transforms.Count == 0)
        {
            throw new InvalidOperationException("No transform scope is open.");
        }

        int top = _transforms.Count - 1;
        int written = _groups.Count == 0 ? 0 : _groups[^1].End;
        if (top < written)
        {
            // The innermost group is the innermost element that is open, because every scope that was opened after it has been closed. The transforms that it
            // covered besides this one are pending again.
            FoldedGroup group = _groups[^1];
            _groups.RemoveAt(_groups.Count - 1);
            if (group.Wrote)
            {
                _ = _buffer.EndElement();
            }
        }

        _transforms.RemoveAt(top);
        _products.RemoveAt(top);
    }

    /// <summary>
    /// Writes the group of the transforms that are pending, as one <c>&lt;g transform="matrix(…)"&gt;</c>; nothing when none is pending or their product is the identity.
    /// Call it before writing anything that belongs inside the current transforms (a shape, a clip group, a group of an artifact).
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The product of the pending transforms is not finite.</exception>
    public void Flush()
    {
        int from = _groups.Count == 0 ? 0 : _groups[^1].End;
        int to = _transforms.Count;
        if (from == to)
        {
            return;
        }

        string value = FormatProduct(_transforms, from, to);
        bool wrote = value != IdentityMatrix;
        if (wrote)
        {
            _ = _buffer.StartElement("g").Attribute(TransformAttribute, value);
        }

        _groups.Add(new FoldedGroup(to, wrote));
    }

    /// <summary>
    /// Writes the pending transforms and opens <c>&lt;g clip-path="url(#cpN)"&gt;</c> for a clip; the caller ends the element when the clip scope closes (SR-SVG-002).
    /// </summary>
    /// <param name="path">The path that clips, in the current space; an empty path clips everything.</param>
    /// <param name="rule">The rule that decides the inside of the path.</param>
    /// <param name="antialias"><see langword="false"/> to ask for hard edges (<c>shape-rendering="crispEdges"</c>).</param>
    /// <returns>The ID of the clip path, <c>{prefix}cp{n}</c>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="rule"/> is not defined, or a coordinate is not finite.</exception>
    public string StartClip(Path path, FillRule rule, bool antialias = true)
    {
        ArgumentNullException.ThrowIfNull(path);
        SvgPageBuffer clipPath = BuildClipPath(path, rule, antialias, _buffer.CoordinateDecimals);
        Flush();
        string id = _definitions.GetOrAdd(SvgDefinitionKind.ClipPath, clipPath);
        _ = _buffer.StartElement("g").Attribute(ClipPathAttribute, "url(#" + id + ")");
        return id;
    }

    /// <summary>Builds the markup of a <c>&lt;clipPath&gt;</c> definition without an ID (FR-SVG-023, SR-SVG-002).</summary>
    /// <param name="path">The path that clips; an empty path gives a clip path without shapes.</param>
    /// <param name="rule">The rule that decides the inside of the path.</param>
    /// <param name="antialias"><see langword="false"/> to ask for hard edges.</param>
    /// <param name="coordinateDecimals">The number of fractional digits of coordinates, 0 to 6 (FR-SVG-018).</param>
    /// <returns>The recorded, open <c>clipPath</c> element, one element in all, to be handed to <see cref="SvgDefinitions.GetOrAdd"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="rule"/> is not defined, <paramref name="coordinateDecimals"/> is outside 0 to 6, or a coordinate is not finite.</exception>
    public static SvgPageBuffer BuildClipPath(Path path, FillRule rule, bool antialias, int coordinateDecimals)
    {
        ArgumentNullException.ThrowIfNull(path);
        var clipPath = new SvgPageBuffer(coordinateDecimals);
        _ = clipPath.StartElement("clipPath").Attribute("clipPathUnits", "userSpaceOnUse");
        if (SvgPathData.StartShape(clipPath, path, FillRule.NonZero))
        {
            // The rule is always written (SR-SVG-002), and StartShape leaves out the default, so the attribute follows here, after the geometry.
            _ = clipPath.Attribute(SvgPathData.ClipRuleAttribute, SvgPathData.FillRuleValue(rule) ?? "nonzero");
            if (!antialias)
            {
                _ = clipPath.Attribute("shape-rendering", "crispEdges");
            }

            _ = clipPath.EndElement();
        }
        else
        {
            // An empty path: the rule of an empty set is moot, but a bad rule is still a mistake of the caller.
            _ = SvgPathData.FillRuleValue(rule);
        }

        return clipPath.EndElement();
    }

    /// <summary>Formats the product of transforms as the value of a <c>transform</c> attribute (SR-SVG-001).</summary>
    /// <param name="transforms">The matrices in the order they were pushed, outermost first.</param>
    /// <returns><c>matrix(m11 m12 m21 m22 m31 m32)</c> of the product, in which a point goes through the last matrix first, with six fractional digits per entry.</returns>
    /// <exception cref="ArgumentOutOfRangeException">An entry of the product is not finite.</exception>
    public static string FormatProduct(IReadOnlyList<Matrix3x2> transforms)
    {
        ArgumentNullException.ThrowIfNull(transforms);
        return FormatProduct(transforms, 0, transforms.Count);
    }

    // The product of transforms[from..to), at least one, in double precision: p × transforms[to - 1] × … × transforms[from].
    private static string FormatProduct(IReadOnlyList<Matrix3x2> transforms, int from, int to)
    {
        if (to <= from)
        {
            return IdentityMatrix;
        }

        Matrix3x2 first = transforms[from];
        double a = first.M11, b = first.M12, c = first.M21, d = first.M22, e = first.M31, f = first.M32;
        for (int i = from + 1; i < to; i++)
        {
            // new = inner × outer: the entries of the inner matrix are rows applied first.
            Matrix3x2 inner = transforms[i];
            double na = (inner.M11 * a) + (inner.M12 * c);
            double nb = (inner.M11 * b) + (inner.M12 * d);
            double nc = (inner.M21 * a) + (inner.M22 * c);
            double nd = (inner.M21 * b) + (inner.M22 * d);
            double ne = (inner.M31 * a) + (inner.M32 * c) + e;
            double nf = (inner.M31 * b) + (inner.M32 * d) + f;
            a = na;
            b = nb;
            c = nc;
            d = nd;
            e = ne;
            f = nf;
        }

        return SvgNumberFormat.FormatMatrix(a, b, c, d, e, f);
    }

    private readonly record struct FoldedGroup(int End, bool Wrote);
}

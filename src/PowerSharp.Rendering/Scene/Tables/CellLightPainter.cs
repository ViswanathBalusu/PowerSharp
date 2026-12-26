// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Layers;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Tables;
using PowerSharp.Tables;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Rendering.Scene;

/// <summary>
/// The 3D format of a table cell (<c>a:cell3D</c>, RR-TBL-013): the light on its fill and the bevel along its edges, as level A of spec 10 section 6.15 gives them to a
/// rectangle. The borders and the text of the cell are drawn above and are not lit.
/// </summary>
/// <remarks>
/// As with shapes there is no light without a light rig, and nothing is lit where the cell has no fill. A merged area is one rectangle. The place of the cell does not matter:
/// a table is never turned, and in a right-to-left table the light still comes from the same side.
/// </remarks>
internal sealed class CellLightPainter
{
    private readonly TableScene _scene;
    private readonly Fill _fill;
    private readonly MaterialShading _shading;
    private readonly BevelShader _shader;
    private readonly ColorF? _plain;
    private readonly Path _rectangle;
    private readonly SizeF _size;
    private readonly Matrix3x2 _toPage;

    private CellLightPainter(TableScene scene, CellLayout cell, Fill fill, Cell3D format, LightRig3D rig)
    {
        _scene = scene;
        _fill = fill;
        _size = TableScene.ToSize(cell.Bounds.Width, cell.Bounds.Height);
        _toPage = scene.GetCellTransform(cell);
        _rectangle = TableScene.GetRectangle(_size);
        PageBuildState page = scene.Element.Page;
        _plain = ThreeDEmitter.GetPlainColors(page, fill, null)?.Face;
        _shading = new MaterialShading(format.Material ?? CellFormat.DefaultMaterial, rig, _plain?.A ?? 1);
        _shader = new BevelShader(Silhouette.Of(_rectangle, 0), _shading, format.Bevel, Vector2.One, 0, page.CancellationToken);
    }

    /// <summary>Gets a value indicating whether the lit cell covers its fill, which is then drawn with those of the other cells.</summary>
    internal bool IsOpaque => _plain is not null && !LightPasses.IsTranslucent(_shading);

    /// <summary>Prepares the light on a cell.</summary>
    /// <param name="scene">The table.</param>
    /// <param name="cell">The cell or merged area.</param>
    /// <param name="format">Its format.</param>
    /// <returns>The painter, or <see langword="null"/> when the cell is flat.</returns>
    internal static CellLightPainter? Of(TableScene scene, CellLayout cell, EffectiveCellFormat format)
    {
        if (format.Cell3D.Value is not { LightRig: { } rig } threeD
            || format.Fill.Value is NoFill
            || cell.Bounds.Width.Emu <= 0
            || cell.Bounds.Height.Emu <= 0
            || ColorModeFilter.Of(scene.Element.Builder) is not (null or { DrawsEffects: true }))
        {
            return null;
        }

        return new CellLightPainter(scene, cell, format.Fill.Value, threeD, rig);
    }

    /// <summary>Draws the light, with the fill of the cell below it unless <see cref="IsOpaque"/>.</summary>
    internal void Paint()
    {
        DisplayListBuilder builder = _scene.Element.Builder;
        using var scope = EmissionScope.Open(builder);
        if (!IsOpaque)
        {
            builder.PushLayer(LightPasses.GetLayer(builder, _shading, [_shader], _toPage));
            CellFillPainter.Fill(_scene, _fill, _rectangle, _size, _toPage);
        }

        using BuilderScope transform = builder.Transform(_toPage);
        if (_plain is { } color)
        {
            using BuilderScope clip = builder.Layer(new LayerParams(1, isolated: true, clipPathId: builder.AddPath(_rectangle)));
            _shader.Draw(builder, light => light.Apply(color), null);
        }
        else
        {
            LightPasses.Draw(builder, _shader);
        }
    }
}

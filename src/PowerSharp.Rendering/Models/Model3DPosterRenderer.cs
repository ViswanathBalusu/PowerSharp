// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using PowerSharp.Imaging;
using PowerSharp.Objects;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Colors.Spaces;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Models;
using PowerSharp.Rendering.Scene;
using PowerSharp.Themes;

namespace PowerSharp.Rendering;

/// <summary>
/// Draws the posters of 3D models from their triangles, as PNG (FR-MED-207). Set <see cref="PowerSharp.Presentation.Model3DPosterRenderer"/> to <see cref="Instance"/>, then a save draws every poster that
/// no longer shows its model.
/// </summary>
/// <remarks>
/// The shading is simple: base colors under the lights of the frame, without textures, reflections and shadows. A model whose base color comes from an image keeps its poster, and so does one with skins, morph
/// targets, compressed data or data in other files.
/// </remarks>
public sealed class Model3DPosterRenderer : IModel3DPosterRenderer
{
    private const double PixelsPerPoint = 2.0;
    private const int MaxLongEdge = 1280;
    private const int MinLongEdge = 64;

    private Model3DPosterRenderer()
    {
    }

    /// <summary>Gets the renderer.</summary>
    public static Model3DPosterRenderer Instance { get; } = new();

    /// <summary>Draws a model as its frame shows it, with two pixels for a point and 1,280 for the longer side at most.</summary>
    /// <param name="frame">The frame, which is in a presentation and has a size.</param>
    /// <param name="cancellationToken">Cancels the drawing.</param>
    /// <returns>A PNG file that is transparent around the model, or <see langword="null"/> for a model that cannot be drawn.</returns>
    public ReadOnlyMemory<byte>? RenderPoster(Model3DFrame frame, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(frame);
        return Render(frame, ((frame.Tree ?? frame.IdTree)?.Parent as SlideBase)?.GetEffectiveTheme(), cancellationToken)?.Png;
    }

    internal static (ReadOnlyMemory<byte> Png, int Width, int Height)? Render(Model3DFrame frame, EffectiveTheme? theme, CancellationToken cancellationToken)
    {
        if (frame.Presentation is not { } presentation || frame.Transform is not { Extent: { Width.Emu: > 0, Height.Emu: > 0 } size } || !presentation.Blobs.TryGet(frame.Model, out _))
        {
            return null;
        }

        using Stream content = presentation.Blobs.Get(frame.Model).OpenRead();
        if (GltfMeshLoader.Load(content, out _, cancellationToken: cancellationToken) is not { HasTextures: false } scene)
        {
            return null;
        }

        var points = new SizeF((float)size.Width.ToPoints(), (float)size.Height.ToPoints());
        (int width, int height) = ThumbnailRenderer.GetSize(points, (int)Math.Clamp(Math.Max(points.Width, points.Height) * PixelsPerPoint, MinLongEdge, MaxLongEdge));

        // A model that is seen through a window has the window of its frame here.
        double viewport = frame.ViewportSize is { Emu: > 0 } side ? (double)side.Emu / size.Width.Emu * width : Math.Max(width, height);
        using RasterImage? image = MeshRasterizer.Render(scene, frame.View, GetLights(frame, theme), viewport, width, height, cancellationToken);
        if (image is null)
        {
            return null;
        }

        using var output = new MemoryStream();
        image.Encode(output, new PngEncoderOptions(), cancellationToken);
        return (output.ToArray(), width, height);
    }

    // A model in the dark is no help, so one without lights gets those of a new model.
    private static MeshLight[] GetLights(Model3DFrame frame, EffectiveTheme? theme)
    {
        IEnumerable<Model3DLight> lit = frame.Lights.Where(static light => light.IsEnabled && light.Kind != Model3DLightKind.Unknown && double.IsFinite(light.Strength));
        MeshLight[] lights = [.. lit.Select(Resolve)];
        return lights.Length > 0 ? lights : [.. Model3DDefaults.Lights.Select(Resolve)];

        MeshLight Resolve(Model3DLight light)
        {
            ColorF color = light.Color is { } spec && theme is not null ? theme.Resolve(spec) : new ColorF(1, 1, 1, 1);
            return new MeshLight(light, SrgbTransfer.Decode(color.R), SrgbTransfer.Decode(color.G), SrgbTransfer.Decode(color.B));
        }
    }
}

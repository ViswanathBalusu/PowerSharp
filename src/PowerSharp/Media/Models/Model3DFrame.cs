// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using PowerSharp.Formats.Pptx.Shapes;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Colors;
using PowerSharp.Shapes;

namespace PowerSharp.Objects;

/// <summary>The factors that scale a 3D model along its axes (<c>am3d:scale</c>).</summary>
/// <param name="X">The factor along the x axis.</param>
/// <param name="Y">The factor along the y axis.</param>
/// <param name="Z">The factor along the z axis.</param>
public readonly record struct Scale3D(double X, double Y, double Z)
{
    /// <summary>Gets the scale that changes nothing.</summary>
    /// <remarks>Maps to <c>am3d:scale</c> ([MS-ODRAWXML]).</remarks>
    public static Scale3D Identity { get; } = new(1, 1, 1);
}

/// <summary>
/// How a 3D model is seen (<c>am3d:camera</c> and <c>am3d:trans</c>, [MS-ODRAWXML] sections 2.31.3.4 and 2.31.3.6). The model is moved by <paramref name="PreTranslation"/>, scaled, rotated and moved by
/// <paramref name="PostTranslation"/>, in this order.
/// </summary>
/// <param name="CameraPosition">Where the camera is.</param>
/// <param name="CameraUp">The direction that is up for the camera.</param>
/// <param name="LookAt">The point that the camera looks at.</param>
/// <param name="FieldOfView">The field of view of a perspective camera, or <see langword="null"/> for an orthographic one.</param>
/// <param name="ModelRotation">The rotation of the model: the latitude is the angle about the x axis, the longitude about the y axis and the revolution about the z axis.</param>
/// <param name="ModelScale">The scale of the model.</param>
/// <param name="PreTranslation">The first move, which sets the center of the rotation.</param>
/// <param name="PostTranslation">The last move.</param>
/// <param name="MetersPerModelUnit">The size of one unit of the model in metres.</param>
public sealed record Model3DView(
    Point3D CameraPosition,
    Vector3D CameraUp,
    Point3D LookAt,
    Angle? FieldOfView,
    Rotation3D ModelRotation,
    Scale3D ModelScale,
    Vector3D PreTranslation,
    Vector3D PostTranslation,
    double MetersPerModelUnit)
{
    /// <summary>Gets the size of the view of an orthographic camera (<c>am3d:orthographic/am3d:sz</c>); a perspective camera does not use it.</summary>
    public double OrthographicSize { get; init; } = 1;
}

/// <summary>The kinds of lights around a 3D model.</summary>
/// <remarks>Maps to the light elements of <c>am3d:model3d</c> ([MS-ODRAWXML]).</remarks>
public enum Model3DLightKind
{
    /// <summary>A light that the format does not define yet (<c>am3d:unkLight</c>).</summary>
    Unknown = 0,

    /// <summary>Light from everywhere (<c>am3d:ambientLight</c>).</summary>
    Ambient = 1,

    /// <summary>Light from a point (<c>am3d:ptLight</c>).</summary>
    Point = 2,

    /// <summary>A cone of light from a point (<c>am3d:spotLight</c>).</summary>
    Spot = 3,

    /// <summary>Parallel light (<c>am3d:dirLight</c>).</summary>
    Directional = 4,
}

/// <summary>A light around a 3D model ([MS-ODRAWXML] sections 2.31.3.1, 2.31.3.2, 2.31.3.10, 2.31.3.13 and 2.31.3.14).</summary>
/// <param name="Kind">The kind.</param>
/// <param name="IsEnabled">Whether the light is on.</param>
/// <param name="Color">The color, or <see langword="null"/> when the file states none.</param>
/// <param name="Strength">The illuminance of an ambient or directional light, the intensity of another one.</param>
/// <param name="Position">Where the light is, for a light with a position.</param>
/// <param name="LookAt">The point that a spot or directional light is aimed at.</param>
/// <param name="Radius">The radius of a point or spot light.</param>
/// <param name="Angle">The angle of the cone of a spot light, or the angular radius of a directional light.</param>
public sealed record Model3DLight(Model3DLightKind Kind, bool IsEnabled, ColorSpec? Color, double Strength, Point3D? Position = null, Point3D? LookAt = null, Length? Radius = null, Angle? Angle = null);

/// <summary>A graphic frame that shows a 3D model (<c>am3d:model3d</c>, spec 15 section 4.13, FR-MED-200).</summary>
public sealed partial class Model3DFrame : GraphicFrame, IPreviewImageOwner, IDetachedCopy
{
    private Func<BlobId> _model;
    private readonly ImmutableArray<Model3DLight> _lights;
    private Model3DInfo? _info;
    private Model3DView _view;
    private PictureFill? _poster;

    internal Model3DFrame(Func<BlobId> model, Model3DView view, ImmutableArray<Model3DLight> lights)
        : base(GraphicDataUriTable.Model3DUri)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(view);
        _model = model;
        _view = view;
        _lights = lights;
    }

    /// <summary>Gets <see cref="ShapeKind.Model3D"/>.</summary>
    /// <remarks>Maps to <c>am3d:model3d</c> ([MS-ODRAWXML]).</remarks>
    public override ShapeKind Kind => ShapeKind.Model3D;

    /// <summary>Gets the model, a binary glTF 2.0 file (<c>am3d:model3d@r:embed</c>).</summary>
    public BlobId Model => _model();

    /// <summary>Gets what the model says about itself, or information without content for a model that is not valid or over the limits. It is read from the model on the first call.</summary>
    /// <exception cref="InvalidOperationException">The frame is not in a presentation, and the information was not read before.</exception>
    /// <remarks>Read from the JSON chunk of a glTF 2.0 file (ISO/IEC 12113).</remarks>
    public Model3DInfo Info
    {
        get
        {
            if (_info is null)
            {
                Presentation presentation = Presentation ?? throw new InvalidOperationException("The model of " + DiagnosticName + " cannot be read, because the frame is not in a presentation.");
                using Stream content = presentation.Blobs.Get(Model).OpenRead();
                _info = Model3DInfoReader.Read(content, out _);
            }

            return _info;
        }
    }

    /// <summary>Gets or sets the camera and the transform of the model. The model itself never changes.</summary>
    /// <exception cref="ArgumentOutOfRangeException">A number of the view is not finite, or the size of a unit or of the view is not above zero.</exception>
    /// <remarks>Maps to <c>am3d:camera</c> and <c>am3d:trans</c> ([MS-ODRAWXML]).</remarks>
    public Model3DView View
    {
        get => _view;
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            if (!double.IsFinite(value.ModelScale.X) || !double.IsFinite(value.ModelScale.Y) || !double.IsFinite(value.ModelScale.Z)
                || !double.IsFinite(value.MetersPerModelUnit) || value.MetersPerModelUnit <= 0
                || !double.IsFinite(value.OrthographicSize) || value.OrthographicSize <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(value), value, "The scales of a view must be finite, and the size of a unit and of the view above zero.");
            }

            if (value != _view)
            {
                ModelProperty.Set(this, ref _view, value);
                MarkPosterStale();
            }
        }
    }

    /// <summary>Gets the lights in file order.</summary>
    /// <remarks>Maps to the light elements of <c>am3d:model3d</c> ([MS-ODRAWXML]).</remarks>
    public IReadOnlyList<Model3DLight> Lights => _lights;

    /// <summary>Gets or sets the picture of the model that is shown without a 3D renderer (<c>am3d:raster/am3d:blip</c>). Only its image and image effects are written; it fills the frame.</summary>
    public PictureFill? Poster
    {
        get => _poster;
        set
        {
            ModelProperty.Set(this, ref _poster, value);
            ModelProperty.Set(this, ref _isPosterStale, false);
            HasPlaceholder = false;
        }
    }

    /// <summary>Gets the name and the version of the renderer that made the poster (<c>am3d:raster@rName</c> and <c>@rVer</c>), or <see langword="null"/>.</summary>
    public string? PosterRenderer { get; internal init; }

    /// <summary>Gets the size of the viewport of the frame (<c>am3d:objViewport@viewportSz</c>), or <see langword="null"/> for a model that is seen through a window (<c>am3d:winViewport</c>).</summary>
    public Length? ViewportSize { get; internal init; }

    PictureFill? IPreviewImageOwner.PreviewImage
    {
        get => Poster;
        set => Poster = value;
    }

    /// <summary>Gives an imported copy the model and the poster of its own presentation.</summary>
    /// <param name="model">The model.</param>
    /// <param name="poster">The poster.</param>
    internal void SetImported(BlobId model, PictureFill? poster)
    {
        _model = () => model;
        _poster = poster;
    }

    Shape IDetachedCopy.CopyContent()
    {
        return new Model3DFrame(_model, _view, _lights) { _info = _info, _poster = _poster, _isPosterStale = _isPosterStale, _isModelReplaced = _isModelReplaced, HasPlaceholder = HasPlaceholder, PosterRenderer = PosterRenderer, ViewportSize = ViewportSize };
    }
}

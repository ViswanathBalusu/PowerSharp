// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Threading;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;

namespace PowerSharp.Pictures;

/// <summary>
/// A picture: the shape kind of the shape tree that shows one image (ECMA-376 Part 1 §19.3.1.37, <c>p:pic</c>; spec 14
/// sections 3.3 and 4.1, FR-IMG-001). The image, its crop, its fill mode and its image effects are the chapter 10
/// <see cref="PictureFill"/> in <see cref="Fill"/>; the outline, effects and 3D of <c>p:spPr</c> are in <see cref="Format"/>.
/// </summary>
/// <remarks>
/// <para>
/// The class is open only to the document model: the chapter 15 media and camera-feed frames derive from it and report their own
/// <see cref="Shape.Kind"/>; no other subclass exists and none can be written outside this library (FR-IMG-001, IR-IMG-001).
/// </para>
/// <para>
/// A frame whose blip has no image, or a handle to an image the presentation does not hold, remains a valid shape: it is kept on
/// save, <see cref="Image"/> or <see cref="NaturalSize"/> report the absence, and it renders as the missing-image placeholder
/// (FR-IMG-003). Picture locks are user-interface hints that no member of the typed API enforces (FR-IMG-021).
/// </para>
/// <para>
/// The editing members of spec 14 section 3.3 (<c>ReplaceImage</c>, the crop methods, <c>ResetSize</c>, <c>SetRelativeScale</c> and
/// <c>GetEffective</c>) are added by the tasks of story S14.06; the geometry, the transform and the other common shape members come
/// from chapter 09 (FR-IMG-008).
/// </para>
/// </remarks>
[ModelHierarchy]
public partial class PictureFrame : Shape
{
    private const string DefaultNamePrefix = "Picture ";

    // A picture without p:blipFill has a fill whose blip has no image (FR-IMG-002); the record is immutable and shared.
    private static readonly PictureFill s_emptyFill = new(new Blip());

    private PictureFill _fill = s_emptyFill;
    private bool _preferRelativeResize = true;
    private Size2D? _frameExtent;
    private ShapeFormat? _format;

    // The natural size last read from the blob store, keyed by the store and the image identity: images are immutable, so the
    // entry stays valid while the key matches. Not versioned; it is derived data.
    private NaturalSizeEntry? _naturalSize;

    /// <summary>
    /// Initializes a detached picture frame without an ID: an empty fill (no image), no locks and <see cref="PreferRelativeResize"/>
    /// set, which is what a <c>p:pic</c> that declares nothing means. The chapter 15 frames call it; API-created pictures use
    /// <see cref="CreateNew"/>.
    /// </summary>
    internal PictureFrame()
    {
    }

    /// <summary>Gets <see cref="ShapeKind.Picture"/>; the chapter 15 frames that derive from this class report their own kind.</summary>
    public override ShapeKind Kind => ShapeKind.Picture;

    /// <summary>
    /// Gets or sets the picture fill (<c>p:blipFill</c>, FR-IMG-002): the <see cref="Blip"/> with the image handles, the crop
    /// (<see cref="PictureFill.SourceRect"/>), the stretch or tile mode, the DPI and the rotate-with-shape flag. It is never
    /// <see langword="null"/>; a picture without an image has a fill whose <see cref="Blip.Image"/> is <see langword="null"/>.
    /// </summary>
    /// <remarks>Assigning a fill equal to the current one changes nothing; any other assignment records one change.</remarks>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>. Nothing changes.</exception>
    public PictureFill Fill
    {
        get => _fill;
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            ModelProperty.Set(this, ref _fill, value);
        }
    }

    /// <summary>
    /// Gets or sets the picture locks (<c>a:picLocks</c>, FR-IMG-020): eleven flags, all <see langword="false"/> by default. They are
    /// the same locks as <see cref="Shape.Locks"/>, seen as the <c>a:picLocks</c> attributes; setting either changes both.
    /// </summary>
    /// <remarks>Locks are hints for user interfaces: no member of the typed API consults them (FR-IMG-021).</remarks>
    public new PictureLocks Locks
    {
        get => PictureLocks.FromFlags(base.Locks);
        set => base.Locks = value.ToFlags();
    }

    /// <summary>
    /// Gets or sets a value indicating whether resizing in a user interface is relative to the original size of the picture
    /// rather than to its current size (<c>p:cNvPicPr@preferRelativeResize</c>, SR-IMG-003); the default is <see langword="true"/>
    /// (FR-IMG-004).
    /// </summary>
    public bool PreferRelativeResize
    {
        get => _preferRelativeResize;
        set => ModelProperty.Set(this, ref _preferRelativeResize, value);
    }

    /// <summary>
    /// Gets a value indicating whether the frame is a camera feed (Cameo, FR-IMG-007): <see langword="true"/> exactly for the
    /// chapter 15 camera-feed frame, whose <see cref="Shape.Kind"/> is <see cref="ShapeKind.CameraFeed"/>.
    /// </summary>
    public bool IsCameo => Kind == ShapeKind.CameraFeed;

    /// <summary>
    /// Gets the raster image of the picture, or the raster fallback of its SVG image (<see cref="Blip.Image"/> of <see cref="Fill"/>);
    /// <see langword="null"/> when the blip has none.
    /// </summary>
    public ImageReference? Image => _fill.Blip.Image;

    /// <summary>
    /// Gets the natural size of the image (FR-IMG-005, spec 14 section 6.1): for a raster image its pixel size divided by its
    /// resolution (96 DPI when the header states none), for a vector image its intrinsic size. The raster image of the blip is
    /// used, or its SVG image when the blip has only that.
    /// </summary>
    /// <remarks>
    /// The value is <see langword="null"/> when the blip has no image, when the frame does not belong to a presentation, when the
    /// presentation does not hold the image (a stale handle, FR-IMG-003) or when the image header is not recognized or names no
    /// size. Only the header of the image is read, once per image; pixels are never decoded.
    /// </remarks>
    /// <exception cref="ObjectDisposedException">The presentation that holds the frame has been disposed.</exception>
    public Size2D? NaturalSize
    {
        get
        {
            Blip blip = _fill.Blip;
            ImageReference? image = blip.Image is { IsDefault: false } raster
                ? raster
                : blip.SvgImage is { IsDefault: false } svg ? svg : null;
            if (image is not { } reference || Presentation is not { } presentation)
            {
                return null;
            }

            BlobStore store = presentation.Blobs;
            NaturalSizeEntry? cached = Volatile.Read(ref _naturalSize);
            if (cached is not null && ReferenceEquals(cached.Store, store) && cached.Id.Equals(reference.Id))
            {
                return cached.Size;
            }

            Size2D? size = ImageNaturalSize.Read(store, reference.Id);
            Volatile.Write(ref _naturalSize, new NaturalSizeEntry(store, reference.Id, size));
            return size;
        }
    }

    /// <summary>
    /// Gets the size of the frame relative to the natural size of the visible part of its image (FR-IMG-006): on each axis the frame
    /// extent divided by the natural extent times the uncropped fraction, <c>1 − left − right</c> horizontally and
    /// <c>1 − top − bottom</c> vertically, with the crop of <see cref="PictureFill.SourceRect"/>. It is 100 percent on both axes
    /// (<see cref="ScaleFactors.Identity"/>) when the natural size or the frame size is unknown.
    /// </summary>
    /// <remarks>
    /// An axis whose crop leaves nothing visible (the insets sum to 100 percent or more) is reported as 100 percent; a scale beyond the
    /// range of <see cref="Ratio"/> is clamped to it.
    /// </remarks>
    public ScaleFactors RelativeScale => ComputeRelativeScale(_frameExtent, NaturalSize, _fill.SourceRect);

    /// <summary>
    /// Gets the declared formatting of the picture: the fill behind the image, the outline, the effects and the 3D of <c>p:spPr</c>
    /// (IR-FMT-003, FR-IMG-008). Never <see langword="null"/>; the object belongs to the frame for its whole life and declares
    /// nothing until a value is assigned.
    /// </summary>
    public ShapeFormat Format => ShapeFormat.GetOrCreate(this, ref _format);

    /// <summary>Gets the formatting if it was created, without creating it; a writer uses it to leave out an empty <c>p:spPr</c> formatting.</summary>
    internal ShapeFormat? FormatOrNull => Volatile.Read(ref _format);

    /// <summary>
    /// Gets or sets the extent of the frame (<c>a:xfrm/a:ext</c>) that <see cref="RelativeScale"/> divides, or <see langword="null"/>
    /// when it is not known. This is the interim source of the frame size until the shape transform of chapter 09 (S09.06) is on
    /// the model; <see cref="RelativeScale"/> then reads the effective frame instead.
    /// </summary>
    internal Size2D? FrameExtent
    {
        get => _frameExtent;
        set => ModelProperty.Set(this, ref _frameExtent, value);
    }

    /// <summary>
    /// Creates a detached picture frame with the defaults PowerPoint writes for an inserted picture (FR-IMG-009):
    /// <see cref="PictureLocks.NoChangeAspect"/> set, <see cref="PreferRelativeResize"/> set, and a fill that stretches the image
    /// with zero fill-rectangle insets (<c>&lt;a:stretch&gt;&lt;a:fillRect/&gt;&lt;/a:stretch&gt;</c>, SR-IMG-007). The geometry of a new
    /// picture is <c>rect</c>, the default of a shape without declared geometry; the name is set by <see cref="ApplyDefaultName"/> once
    /// the frame has an ID.
    /// </summary>
    /// <param name="blip">The image of the picture.</param>
    /// <returns>The frame.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="blip"/> is <see langword="null"/>.</exception>
    internal static PictureFrame CreateNew(Blip blip)
    {
        ArgumentNullException.ThrowIfNull(blip);
        var frame = new PictureFrame
        {
            Fill = new PictureFill(blip, mode: new StretchMode(RelativeRect.None)),
            Locks = new PictureLocks(NoChangeAspect: true),
        };
        return frame;
    }

    /// <summary>
    /// Names the frame "Picture N" with N its shape ID, as PowerPoint names inserted pictures (FR-IMG-009). The API that inserts a
    /// new picture calls it after the tree gave the frame its ID; a frame without an ID keeps its name.
    /// </summary>
    internal void ApplyDefaultName()
    {
        if (Id != 0)
        {
            Name = DefaultNamePrefix + Id.ToString(CultureInfo.InvariantCulture);
        }
    }

    /// <summary>Computes the relative scale of FR-IMG-006 from a frame extent, a natural size and a crop.</summary>
    /// <param name="frame">The frame extent, or <see langword="null"/> when unknown.</param>
    /// <param name="natural">The natural size of the image, or <see langword="null"/> when unknown.</param>
    /// <param name="crop">The crop (<c>a:srcRect</c>), or <see langword="null"/> for an uncropped image.</param>
    /// <returns>The scale on each axis; 100 percent on both when either size is unknown.</returns>
    internal static ScaleFactors ComputeRelativeScale(Size2D? frame, Size2D? natural, RelativeRect? crop)
    {
        if (frame is not { } f || natural is not { } n)
        {
            return ScaleFactors.Identity;
        }

        RelativeRect c = crop ?? RelativeRect.None;
        return new ScaleFactors(
            AxisScale(f.Width.Emu, n.Width.Emu, c.Left, c.Right),
            AxisScale(f.Height.Emu, n.Height.Emu, c.Top, c.Bottom));
    }

    // frame ÷ (natural × (1 − near − far)) as a ratio: frame × 100,000 × 100,000 ÷ (natural × visible units).
    private static Ratio AxisScale(long frame, long natural, Ratio near, Ratio far)
    {
        long visibleUnits = Ratio.UnitsPerWhole - (long)near.Units - far.Units;
        if (natural <= 0 || visibleUnits <= 0)
        {
            return Ratio.One;
        }

        double units = frame * ((double)Ratio.UnitsPerWhole * Ratio.UnitsPerWhole) / (natural * (double)visibleUnits);
        double rounded = Math.Round(units, MidpointRounding.AwayFromZero);
        return new Ratio((int)Math.Clamp(rounded, int.MinValue, int.MaxValue));
    }

    private sealed record NaturalSizeEntry(BlobStore Store, BlobId Id, Size2D? Size);
}



using System;
using PowerSharp.Formats.Pptx.Shapes;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;

namespace PowerSharp.Objects;

/// <summary>How an embedded object follows the color scheme of the slide (<c>p:embed@followColorScheme</c>).</summary>
public enum OleColorScheme
{
    /// <summary><c>none</c>: the object keeps its colors.</summary>
    /// <remarks>Maps to <c>p:embed@followColorScheme</c> (ECMA-376 Part 1, PresentationML).</remarks>
    None = 0,

    /// <summary><c>full</c>.</summary>
    /// <remarks>Maps to <c>p:embed@followColorScheme</c> (ECMA-376 Part 1, PresentationML).</remarks>
    Full = 1,

    /// <summary><c>textAndBackground</c>.</summary>
    /// <remarks>Maps to <c>p:embed@followColorScheme</c> (ECMA-376 Part 1, PresentationML).</remarks>
    TextAndBackground = 2,
}

/// <summary>A graphic frame that holds an OLE object (<c>p:oleObj</c>, spec 15 section 4.7, FR-MED-090).</summary>
public sealed partial class OleObjectFrame : GraphicFrame, IPreviewImageOwner, IDetachedCopy
{
    private string? _progId;
    private string? _objectName;
    private OleObjectSource _source;
    private PictureFill? _preview;
    private string? _previewTitle;
    private OleColorScheme _followColorScheme;
    private Size2D? _imageSize;

    internal OleObjectFrame(OleObjectSource source)
        : base(GraphicDataUriTable.OleUri)
    {
        ArgumentNullException.ThrowIfNull(source);
        _source = source;
    }

    /// <summary>Gets <see cref="ShapeKind.OleObject"/>.</summary>
    /// <remarks>Maps to <c>p:oleObj</c> (ECMA-376 Part 1, PresentationML).</remarks>
    public override ShapeKind Kind => ShapeKind.OleObject;

    /// <summary>Gets or sets the programmatic identifier (<c>p:oleObj@progId</c>).</summary>
    public string? ProgId
    {
        get => _progId;
        set => ModelProperty.Set(this, ref _progId, value);
    }

    /// <summary>Gets or sets the object name (<c>p:oleObj@name</c>).</summary>
    public string? ObjectName
    {
        get => _objectName;
        set => ModelProperty.Set(this, ref _objectName, value);
    }

    /// <summary>Gets the embedded data or the link.</summary>
    /// <remarks>Maps to <c>p:embed</c> and <c>p:link</c> (ECMA-376 Part 1, PresentationML).</remarks>
    public OleObjectSource Source => _source;

    /// <summary>Gets or sets the preview picture (<c>p:oleObj/p:pic</c>). Setting it says that it shows the object as it is now.</summary>
    public PictureFill? Preview
    {
        get => _preview;
        set
        {
            ModelProperty.Set(this, ref _isPreviewStale, false);
            ModelProperty.Set(this, ref _preview, value);
        }
    }

    /// <summary>Gets or sets the title of the preview picture (<c>p:pic/p:nvPicPr/p:cNvPr@title</c>, FR-MED-099).</summary>
    public string? PreviewTitle
    {
        get => _previewTitle;
        set => ModelProperty.Set(this, ref _previewTitle, value);
    }

    /// <summary>Gets or sets how an embedded object follows the color scheme (<c>p:embed@followColorScheme</c>).</summary>
    public OleColorScheme FollowColorScheme
    {
        get => _followColorScheme;
        set
        {
            ModelProperty.ThrowIfUndefined(value, nameof(value));
            ModelProperty.Set(this, ref _followColorScheme, value);
        }
    }

    /// <summary>Gets or sets the size of the object's image (<c>p:oleObj@imgW</c> and <c>@imgH</c>).</summary>
    public Size2D? ImageSize
    {
        get => _imageSize;
        set => ModelProperty.Set(this, ref _imageSize, value);
    }

    PictureFill? IPreviewImageOwner.PreviewImage
    {
        get => Preview;
        set => Preview = value;
    }

    Shape IDetachedCopy.CopyContent()
    {
        return new OleObjectFrame(_source)
        {
            _progId = _progId,
            _objectName = _objectName,
            _displayAsIcon = _displayAsIcon,
            _isSourceReplaced = _isSourceReplaced,
            _isPreviewStale = _isPreviewStale,
            _preview = _preview,
            _previewTitle = _previewTitle,
            _followColorScheme = _followColorScheme,
            _imageSize = _imageSize,
        };
    }

    /// <summary>Gives a detached copy the data and the preview of the presentation that it goes to. The preview shows the same as before, so it stays stale if it was.</summary>
    /// <param name="source">The data.</param>
    /// <param name="preview">The preview.</param>
    internal void SetImported(OleObjectSource source, PictureFill? preview)
    {
        ArgumentNullException.ThrowIfNull(source);
        _source = source;
        _preview = preview;
    }
}

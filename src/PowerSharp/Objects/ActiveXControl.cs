

using System;
using System.Collections.Generic;
using System.IO;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Shapes;

namespace PowerSharp.Objects;

/// <summary>How a control keeps its properties (<c>ax:ocx@ax:persistence</c>).</summary>
public enum ActiveXPersistence
{
    /// <summary>Not recognized.</summary>
    /// <remarks>Maps to <c>ax:ocx@ax:persistence</c> ([MS-OFFMACRO]).</remarks>
    Unknown = 0,

    /// <summary><c>persistPropertyBag</c>.</summary>
    /// <remarks>Maps to <c>ax:ocx@ax:persistence</c> ([MS-OFFMACRO]).</remarks>
    PropertyBag = 1,

    /// <summary><c>persistStream</c>.</summary>
    /// <remarks>Maps to <c>ax:ocx@ax:persistence</c> ([MS-OFFMACRO]).</remarks>
    Stream = 2,

    /// <summary><c>persistStreamInit</c>.</summary>
    /// <remarks>Maps to <c>ax:ocx@ax:persistence</c> ([MS-OFFMACRO]).</remarks>
    StreamInit = 3,

    /// <summary><c>persistStorage</c>.</summary>
    /// <remarks>Maps to <c>ax:ocx@ax:persistence</c> ([MS-OFFMACRO]).</remarks>
    Storage = 4,
}

/// <summary>Class identifiers of controls.</summary>
/// <remarks>Maps to <c>ax:ocx@ax:classid</c> ([MS-OFFMACRO]).</remarks>
public static class ActiveXClassIds
{
    /// <summary>Gets the class of Windows Media Player.</summary>
    /// <remarks>Maps to <c>ax:ocx@ax:classid</c> ([MS-OFFMACRO]).</remarks>
    public static Guid WindowsMediaPlayer { get; } = new("6BF52A52-394A-11D3-B153-00C04F79FAA6");
}

/// <summary>A control of a slide, an item of <c>Slide.Controls</c> (<c>p:control</c>, spec 15 section 4.9, FR-MED-130).</summary>
public sealed partial class ActiveXControl : ModelNode, IPreviewImageOwner
{
    private string _name;
    private PictureFill? _fallback;
    private readonly Lazy<BlobId>? _binaryData;

    internal ActiveXControl(string name, Guid classId, ActiveXPersistence persistence, ShapeFrame frame, IEnumerable<ActiveXProperty>? properties = null, Func<BlobId>? binaryData = null, Func<BlobId, Stream>? open = null)
    {
        ArgumentNullException.ThrowIfNull(name);
        _name = name;
        ClassId = classId;
        Persistence = persistence;
        _frame = frame;
        _properties = properties is null ? [] : [.. properties];
        _binaryData = binaryData is null ? null : new Lazy<BlobId>(binaryData);
        _decoded = CreateDecoder(open);
    }

    /// <summary>Gets or sets the name (<c>p:control@name</c>).</summary>
    public string Name
    {
        get => _name;
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            ModelProperty.Set(this, ref _name, value);
        }
    }

    /// <summary>Gets the class of the control (<c>ax:classid</c>).</summary>
    public Guid ClassId { get; }

    /// <summary>Gets how the control keeps its properties.</summary>
    /// <remarks>Maps to <c>ax:ocx@ax:persistence</c> ([MS-OFFMACRO]).</remarks>
    public ActiveXPersistence Persistence { get; }

    /// <summary>Gets the binary persistence part, or <see langword="null"/>. It is kept byte for byte.</summary>
    /// <remarks>Maps to <c>ax:ocx@r:id</c> ([MS-OFFMACRO]).</remarks>
    public BlobId? BinaryData => _binaryData?.Value;

    /// <summary>Gets or sets the fallback picture.</summary>
    /// <remarks>Maps to <c>p:control/p:pic</c> (ECMA-376 Part 1, PresentationML).</remarks>
    public PictureFill? Fallback
    {
        get => _fallback;
        set => ModelProperty.Set(this, ref _fallback, value);
    }

    PictureFill? IPreviewImageOwner.PreviewImage
    {
        get => Fallback;
        set => Fallback = value;
    }
}

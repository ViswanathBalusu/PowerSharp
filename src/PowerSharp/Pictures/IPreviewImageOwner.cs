

using PowerSharp.Formatting;

namespace PowerSharp.Pictures;

/// <summary>A node other than a picture frame that shows a stored picture: an OLE preview, a zoom image or a control fallback.</summary>
internal interface IPreviewImageOwner
{
    PictureFill? PreviewImage { get; set; }
}

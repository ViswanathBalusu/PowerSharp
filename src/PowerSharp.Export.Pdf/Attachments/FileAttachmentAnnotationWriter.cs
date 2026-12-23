// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Objects;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Export.Pdf.Attachments;

/// <summary>The paperclip annotation at the frame of an embedded object (spec 27 FR-PDF-404).</summary>
internal static class FileAttachmentAnnotationWriter
{
    private const double Width = 12;
    private const double Height = 20;

    /// <summary>Describes the annotation of a frame.</summary>
    /// <param name="frame">The frame.</param>
    /// <param name="file">The object number of the file specification.</param>
    /// <param name="pageHeight">The height of the page in units of default user space.</param>
    /// <param name="userUnit">The points of one unit.</param>
    /// <returns>The annotation: an icon at the upper right corner inside the frame.</returns>
    public static PdfPageAnnotation Create(OleObjectFrame frame, int file, double pageHeight, double userUnit)
    {
        Rect2D bounds = frame.GetSlideBounds();
        double right = (bounds.X.ToPoints() + bounds.Width.ToPoints()) / userUnit;
        double top = bounds.Y.ToPoints() / userUnit;
        string contents = string.IsNullOrWhiteSpace(frame.AltText) ? frame.Name : frame.AltText;
        return new PdfPageAnnotation(
            right - Width,
            pageHeight - top - Height,
            Width,
            Height,
            contents,
            "1 1 1 rg 0 0 12 20 re f 0.2 0.2 0.2 RG 1.2 w 1 J 1 j 4 6 m 4 16 l 4 19 9 19 9 16 c 9 4 l 9 1 2 1 2 4 c 2 14 l S\n"u8.ToArray(),
            values =>
            {
                values.WriteName("Subtype"u8);
                values.WriteName("FileAttachment"u8);
                values.WriteName("FS"u8);
                values.WriteReference(file);
                values.WriteName("Name"u8);
                values.WriteName("Paperclip"u8);
            });
    }
}

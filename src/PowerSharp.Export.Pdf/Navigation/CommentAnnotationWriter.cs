// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Export.Pdf.Writer;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;

namespace PowerSharp.Export.Pdf.Navigation;

/// <summary>A slide comment with its replies as a <c>/Text</c> annotation (spec 27 FR-PDF-405).</summary>
internal static class CommentAnnotationWriter
{
    private const double Size = 20;

    /// <summary>Describes the annotation of a comment.</summary>
    /// <param name="slide">The slide of the comment.</param>
    /// <param name="comment">A comment that is not a reply.</param>
    /// <param name="pageHeight">The height of the page in units of default user space.</param>
    /// <param name="userUnit">The points of one unit.</param>
    /// <param name="dateForm">The spelling of dates in the version of the file.</param>
    /// <returns>The annotation, with its upper left corner at the anchor of the comment.</returns>
    public static PdfPageAnnotation Create(Slide slide, Comment comment, double pageHeight, double userUnit, PdfDateForm dateForm)
    {
        (double x, double y) = GetAnchor(slide, comment);
        var contents = new StringBuilder(comment.Text);
        foreach (Comment reply in comment.Replies)
        {
            _ = contents.Append("\n\n").Append(reply.Author.Name).Append(": ").Append(reply.Text);
        }

        return new PdfPageAnnotation(
            x / userUnit,
            pageHeight - (y / userUnit) - Size,
            Size,
            Size,
            contents.ToString(),
            "1 0.85 0.3 rg 0 0 20 20 re f 0.25 0.25 0.25 RG 1 w 0.5 0.5 19 19 re S 4 14 m 16 14 l 4 10 m 16 10 l 4 6 m 12 6 l S\n"u8.ToArray(),
            values =>
            {
                values.WriteName("Subtype"u8);
                values.WriteName("Text"u8);
                values.WriteName("T"u8);
                values.WriteTextString(comment.Author.Name);
                if (comment.Created is { } created)
                {
                    values.WriteName("M"u8);
                    values.WriteDate(created, dateForm);
                }

                values.WriteName("Name"u8);
                values.WriteName("Comment"u8);
            });
    }

    // The position of the comment, else the upper right corner of the shape it is about, else the upper left corner of the slide.
    private static (double X, double Y) GetAnchor(Slide slide, Comment comment)
    {
        if (comment.Position is { } position)
        {
            return (position.X.ToPoints(), position.Y.ToPoints());
        }

        uint? id = comment.Anchor switch
        {
            ShapeAnchor shape => shape.ShapeId,
            TextRangeAnchor range => range.ShapeId,
            _ => null,
        };
        if (id is { } shapeId && slide.Shapes.FindById(shapeId) is Shape anchored)
        {
            Rect2D bounds = anchored.GetSlideBounds();
            return (bounds.X.ToPoints() + bounds.Width.ToPoints(), bounds.Y.ToPoints());
        }

        return (0, 0);
    }
}

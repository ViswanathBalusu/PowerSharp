// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using PowerSharp.RichText;
using PowerSharp.Shapes;

namespace PowerSharp.Export.Pdf;

/// <summary>Reads the text of shapes, in groups too.</summary>
internal static class SlideText
{
    public static IEnumerable<Run> GetRuns(ShapeTree shapes)
    {
        foreach (Shape shape in shapes.Descendants())
        {
            if ((shape as AutoShape)?.TextBody is not { } body)
            {
                continue;
            }

            foreach (Paragraph paragraph in body.Paragraphs)
            {
                foreach (Run run in paragraph.Runs)
                {
                    yield return run;
                }
            }
        }
    }
}

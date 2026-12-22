// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Equations;
using PowerSharp.Export.Web.Html;
using PowerSharp.RichText;

namespace PowerSharp.Export.Web.Text;

// What the items of a paragraph hold (FR-WEB-135, FR-WEB-136).
internal static class InlineContentMapper
{
    public static string GetText(InlineItem item, int? slideNumber)
    {
        return item switch
        {
            Run run => run.Text,
            // The stored text of a slide number is that of the last save.
            TextField field when field.Type.Equals(FieldType.SlideNumber) && slideNumber is { } number => number.ToString(CultureInfo.InvariantCulture),
            TextField field => field.CachedText,
            _ => string.Empty,
        };
    }

    // Text with its line breaks, and its tabs kept as they are.
    public static void WriteText(HtmlWriter writer, string text)
    {
        int start = 0;
        for (int i = 0; i <= text.Length; i++)
        {
            if (i < text.Length && text[i] is not ('\t' or '\v' or '\n'))
            {
                continue;
            }

            if (i > start)
            {
                _ = writer.Text(text[start..i]);
            }

            if (i < text.Length)
            {
                if (text[i] == '\t')
                {
                    _ = writer.StartElement("span").Attribute("style", "white-space:pre").Text("\t").EndElement();
                }
                else
                {
                    _ = writer.StartElement("br").EndElement();
                }
            }

            start = i + 1;
        }
    }

    public static void WriteMath(HtmlWriter writer, MathItem math, bool asMathML)
    {
        if (asMathML)
        {
            // The converter writes MathML Core itself and escapes the text of the equation.
            _ = writer.Raw(math.ToMathML(new MathMLWriteOptions(MathMLProfile.Core, IncludeLatexAnnotation: false, Display: false)));
        }
        else
        {
            WriteText(writer, math.ToUnicodeMath());
        }
    }
}

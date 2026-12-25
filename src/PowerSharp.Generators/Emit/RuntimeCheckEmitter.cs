// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;

namespace PowerSharp.Generators.Emit;

/// <summary>
/// Writes the class that the layout classes of a template share: it finds a layout by name and type and a placeholder by type and index, and throws <c>TemplateMismatchException</c> with both names when the
/// template at run time has no such thing (T40.29.04, FR-ENH-242).
/// </summary>
internal static class RuntimeCheckEmitter
{
    /// <summary>The name of the class.</summary>
    public const string ClassName = "TemplateCheck";

    private const string Source = """
        internal static class TemplateCheck
        {
            internal static global::PowerSharp.SlideLayout FindLayout(global::PowerSharp.Presentation presentation, string name, string type, int ordinal)
            {
                if (presentation is null)
                {
                    throw new global::System.ArgumentNullException(nameof(presentation));
                }

                bool named = false;
                foreach (global::PowerSharp.SlideLayout layout in presentation.Layouts)
                {
                    if (!string.Equals(layout.Name ?? "", name, global::System.StringComparison.Ordinal))
                    {
                        continue;
                    }

                    named = true;
                    if (string.Equals(layout.LayoutTypeToken, type, global::System.StringComparison.Ordinal) && ordinal-- == 0)
                    {
                        return layout;
                    }
                }

                throw new global::PowerSharp.Templates.TemplateMismatchException(
                    named
                        ? "The layout \"" + name + "\" of the template is not of the type \"" + type + "\" any more. Build again with the template that the program uses."
                        : "The template has no layout \"" + name + "\". Build again with the template that the program uses.",
                    name);
            }

            internal static global::PowerSharp.Shapes.Shape Find(global::PowerSharp.SlideBase page, string layout, string name, string type, uint index)
            {
                foreach (global::PowerSharp.Shapes.Shape shape in page.Shapes.Descendants())
                {
                    if (shape.Placeholder is { } placeholder && placeholder.EffectiveIndex == index
                        && string.Equals(placeholder.TypeToken, type, global::System.StringComparison.Ordinal))
                    {
                        return shape;
                    }
                }

                throw new global::PowerSharp.Templates.TemplateMismatchException(
                    "The layout \"" + layout + "\" of the template has no placeholder \"" + name + "\" of the type \"" + type + "\" with the index "
                        + index.ToString(global::System.Globalization.CultureInfo.InvariantCulture) + ". Build again with the template that the program uses.",
                    layout,
                    name);
            }
        }
        """;

    /// <summary>Writes the class.</summary>
    public static void Emit(StringBuilder text)
    {
        PlaceholderTypeEmitter.Lines(text, Source);
    }
}

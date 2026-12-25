// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Text;

namespace PowerSharp.Generators.Emit;

/// <summary>
/// Writes the types of the placeholders, by role (T40.29.03): text, picture, table, chart, content and everything else. They are written beside the layout classes, because the library has no public API for the
/// generator (docs/api/namespaces.md, EN-13).
/// </summary>
internal static class PlaceholderTypeEmitter
{
    /// <summary>The names of the types.</summary>
    public static readonly string[] TypeNames =
    [
        "LayoutPlaceholder", "TextPlaceholder", "PicturePlaceholder", "TablePlaceholder", "ChartPlaceholder", "ContentPlaceholder", "OtherPlaceholder",
    ];

    private const string Base = """
        /// <summary>A placeholder of a slide.</summary>
        public abstract class LayoutPlaceholder
        {
            private readonly global::PowerSharp.Slide _slide;

            private protected LayoutPlaceholder(global::PowerSharp.Slide slide, global::PowerSharp.Shapes.Shape shape)
            {
                _slide = slide;
                Shape = shape;
            }

            /// <summary>Gets the shape on the slide: the empty placeholder, or what was inserted into it.</summary>
            public global::PowerSharp.Shapes.Shape Shape { get; private set; }

            private protected global::PowerSharp.RichText.TextBody TextBody => Empty().EnsureTextBody();

            private protected global::PowerSharp.Pictures.PictureFrame AddPicture(global::PowerSharp.Pictures.ImageReference image, global::PowerSharp.Pictures.AddPictureOptions? options)
            {
                global::PowerSharp.Pictures.PictureFrame picture = _slide.Shapes.Shapes.InsertPicture(Empty(), image, options);
                Shape = picture;
                return picture;
            }

            private protected global::PowerSharp.Tables.Table AddTable(int rows, int columns, global::PowerSharp.Tables.AddTableOptions? options)
            {
                global::PowerSharp.Shapes.AutoShape box = Empty();
                global::PowerSharp.Tables.Table table = _slide.Shapes.Shapes.InsertTable(_slide.Shapes.Shapes.IndexOf(box), rows, columns, box.GetEffectiveFrame().Value.Bounds, options);
                Replace(box, table);
                return table;
            }

            private protected global::PowerSharp.Charts.ChartFrame AddChart(global::PowerSharp.Charts.ChartType type, global::PowerSharp.Charts.NewChartData? data)
            {
                global::PowerSharp.Shapes.AutoShape box = Empty();
                global::PowerSharp.Charts.ChartFrame chart = _slide.Shapes.Shapes.InsertChart(_slide.Shapes.Shapes.IndexOf(box), type, box.GetEffectiveFrame().Value.Bounds, data);
                Replace(box, chart);
                return chart;
            }

            private global::PowerSharp.Shapes.AutoShape Empty()
            {
                return Shape as global::PowerSharp.Shapes.AutoShape ?? throw new global::System.InvalidOperationException("The placeholder \"" + Shape.Name + "\" holds something else already.");
            }

            private void Replace(global::PowerSharp.Shapes.Shape box, global::PowerSharp.Shapes.Shape made)
            {
                made.Placeholder = box.Placeholder;
                made.Name = box.Name;
                _slide.Shapes.Shapes.Remove(box);
                Shape = made;
            }
        }
        """;

    private const string Text = """
            /// <summary>Gets or sets the text, as one paragraph for each line. Setting it keeps the format of the text.</summary>
            public string Text
            {
                get => TextBody.GetPlainText();
                set => TextBody.SetText(value);
            }

            /// <summary>Gets the text body, for formatted text.</summary>
            public global::PowerSharp.RichText.TextBody Body => TextBody;
        """;

    private const string Picture = """
            /// <summary>Puts a picture into the placeholder. Give it an alternative text.</summary>
            public global::PowerSharp.Pictures.PictureFrame #(global::PowerSharp.Pictures.ImageReference image, global::PowerSharp.Pictures.AddPictureOptions? options = null)
            {
                return AddPicture(image, options);
            }
        """;

    private const string Table = """
            /// <summary>Puts an empty table into the placeholder.</summary>
            public global::PowerSharp.Tables.Table #(int rows, int columns, global::PowerSharp.Tables.AddTableOptions? options = null)
            {
                return AddTable(rows, columns, options);
            }
        """;

    private const string Chart = """
            /// <summary>Puts a chart into the placeholder; without data it has sample data.</summary>
            public global::PowerSharp.Charts.ChartFrame #(global::PowerSharp.Charts.ChartType type, global::PowerSharp.Charts.NewChartData? data = null)
            {
                return AddChart(type, data);
            }
        """;

    /// <summary>Writes the types.</summary>
    public static void Emit(StringBuilder text)
    {
        Lines(text, Base);
        Type(text, "TextPlaceholder", "A title, subtitle or text placeholder.", [Text]);
        Type(text, "PicturePlaceholder", "A picture placeholder.", [Picture.Replace("#", "Insert")]);
        Type(text, "TablePlaceholder", "A table placeholder.", [Table.Replace("#", "Insert")]);
        Type(text, "ChartPlaceholder", "A chart placeholder.", [Chart.Replace("#", "Insert")]);
        Type(text, "ContentPlaceholder", "A placeholder for text, a picture, a table or a chart.", [Text, Picture.Replace("#", "InsertPicture"), Table.Replace("#", "InsertTable"), Chart.Replace("#", "InsertChart")]);
        Type(text, "OtherPlaceholder", "A placeholder for something else, such as a video or a diagram.", []);
    }

    /// <summary>Writes lines at the first level of a namespace.</summary>
    internal static void Lines(StringBuilder text, string source)
    {
        foreach (string line in source.Replace("\r", "").Split('\n'))
        {
            LayoutClassEmitter.Line(text, line.Length == 0 ? 0 : 1, line);
        }
    }

    private static void Type(StringBuilder text, string name, string summary, IReadOnlyList<string> members)
    {
        Lines(text, "\n/// <summary>" + summary + "</summary>\npublic sealed class " + name + " : LayoutPlaceholder\n{\n    internal " + name
            + "(global::PowerSharp.Slide slide, global::PowerSharp.Shapes.Shape shape)\n        : base(slide, shape)\n    {\n    }");
        foreach (string member in members)
        {
            Lines(text, "\n" + member);
        }

        Lines(text, "}");
    }
}

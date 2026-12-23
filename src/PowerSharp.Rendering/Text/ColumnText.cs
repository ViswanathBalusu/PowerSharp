// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using PowerSharp.RichText;
using PowerSharp.Text.Layout;

namespace PowerSharp.Rendering.Text;

public static partial class TextLayoutExtensions
{
    extension(TextBody body)
    {
        /// <summary>
        /// Gets the text that each column of the body shows (FR-LYT-311), in the form that agents read: a line break and the end of a paragraph are <c>\n</c>. A paragraph
        /// that goes on in the next column is divided between the two texts without a character in between.
        /// </summary>
        /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
        /// <param name="cancellationToken">Cancels the layout.</param>
        /// <returns>One text for each column in reading order; a column without lines has an empty one. Lines that the overflow setting hides are left out.</returns>
        /// <exception cref="ArgumentNullException">The body is <see langword="null"/>.</exception>
        /// <exception cref="InvalidOperationException">No shape with a size and no table cell shows the body.</exception>
        /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
        public IReadOnlyList<string> SplitByColumns(MeasureOptions? options = null, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(body);
            var text = PlacedText.Create(body, options, cancellationToken);
            return ColumnText.Split(body, text.Layout, text.Input.Box.ColumnCount);
        }
    }
}

/// <summary>Divides the agent text of a body between the columns of its layout.</summary>
internal static class ColumnText
{
    internal static IReadOnlyList<string> Split(TextBody body, TextLayout layout, int columnCount)
    {
        string[] result = new string[Math.Max(columnCount, layout.Columns.Count)];
        Array.Fill(result, string.Empty);
        var builder = new StringBuilder();
        for (int i = 0; i < layout.Columns.Count; i++)
        {
            LayoutColumn column = layout.Columns[i];
            _ = builder.Clear();
            for (int line = column.FirstLine; line < column.FirstLine + column.LineCount;)
            {
                int paragraph = layout.Lines[line].ParagraphIndex;
                int start = layout.Lines[line].Start;
                int end = start;
                _ = line > column.FirstLine ? builder.Append('\n') : builder;
                for (; line < column.FirstLine + column.LineCount && layout.Lines[line].ParagraphIndex == paragraph; line++)
                {
                    end = Math.Max(end, layout.Lines[line].Start + layout.Lines[line].Length);
                }

                _ = builder.Append(body.Paragraphs[paragraph].Text, start, end - start);
            }

            result[i] = builder.ToString();
        }

        return Array.AsReadOnly(result);
    }
}

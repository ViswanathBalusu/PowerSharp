// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Import.Pdf.Content;
using PowerSharp.Import.Pdf.Diagnostics;
using PowerSharp.Import.Pdf.Document;
using PowerSharp.Import.Pdf.Syntax;

namespace PowerSharp.Import.Pdf.Text;

/// <summary>The operators of text (ISO 32000-2 sections 9.3 and 9.4, spec 31 FR-IMP-220, FR-IMP-221).</summary>
/// <param name="store">The objects of the file.</param>
internal sealed class TextOperators(PdfObjectStore store)
{
    /// <summary>Gets or sets the text position of the content stream that is interpreted.</summary>
    public TextPosition Position { get; set; } = new();

    /// <summary>Applies an operator.</summary>
    /// <param name="operation">The operator.</param>
    /// <param name="operands">Its operands.</param>
    /// <param name="state">The graphics state.</param>
    /// <param name="resources">The resources of the content.</param>
    /// <param name="shown">The string or array that the operator shows now, or <see langword="null"/>.</param>
    /// <returns><see langword="false"/> when it is not an operator of text.</returns>
    public bool TryApply(PdfOperator operation, ReadOnlySpan<ContentOperand> operands, GraphicsState state, PdfDictionary resources, out PdfObject? shown)
    {
        ArgumentNullException.ThrowIfNull(state);
        shown = null;
        double number = operands.IsEmpty ? 0 : operands[0].Number;
        PdfTextState text = state.Text;
        switch (operation)
        {
            case PdfOperator.BeginText or PdfOperator.EndText:
                Position.Reset();
                return true;

            case PdfOperator.SetCharacterSpacing:
                state.Text = text with { CharacterSpacing = number };
                return true;

            case PdfOperator.SetWordSpacing:
                state.Text = text with { WordSpacing = number };
                return true;

            case PdfOperator.SetHorizontalScaling:
                state.Text = text with { HorizontalScaling = number };
                return true;

            case PdfOperator.SetLeading:
                state.Text = text with { Leading = number };
                return true;

            case PdfOperator.SetTextRise:
                state.Text = text with { Rise = number };
                return true;

            case PdfOperator.SetTextRendering:
                if (number is >= 0 and <= RenderModes.Last && number == Math.Floor(number))
                {
                    state.Text = text with { RenderingMode = (int)number };
                }
                else
                {
                    store.Guard.Aggregator?.Report(DiagnosticDescriptors.PdfSyntaxRecovered);
                }

                return true;

            case PdfOperator.SetFont:
                SetFont((PdfName)operands[0].Value!, operands[1].Number, state, resources);
                return true;

            case PdfOperator.MoveText:
                Position.MoveLine(number, operands[1].Number);
                return true;

            case PdfOperator.MoveTextSetLeading:
                state.Text = text with { Leading = -operands[1].Number };
                Position.MoveLine(number, operands[1].Number);
                return true;

            case PdfOperator.SetTextMatrix:
                Position.Set(new PdfMatrix(number, operands[1].Number, operands[2].Number, operands[3].Number, operands[4].Number, operands[5].Number));
                return true;

            case PdfOperator.NextLine:
                Position.MoveLine(0, -text.Leading);
                return true;

            case PdfOperator.ShowText or PdfOperator.ShowTextAdjusted:
                shown = operands[0].Value;
                return true;

            case PdfOperator.NextLineShowText:
                Position.MoveLine(0, -text.Leading);
                shown = operands[0].Value;
                return true;

            case PdfOperator.NextLineShowTextSpaced:
                state.Text = text with { WordSpacing = number, CharacterSpacing = operands[1].Number };
                Position.MoveLine(0, -text.Leading);
                shown = operands[2].Value;
                return true;

            default:
                return false;
        }
    }

    private void SetFont(PdfName name, double size, GraphicsState state, PdfDictionary resources)
    {
        PdfObject? font = XObjectDispatch.FindResource(store, resources, "Font"u8, name);
        if (store.Resolve(font) is PdfDictionary dictionary)
        {
            state.Text = state.Text with { Font = dictionary, FontReference = font as PdfReference, FontSize = size };
        }
        else
        {
            ContentParser.ReportSkipped(store.Guard, name.Text);
        }
    }
}

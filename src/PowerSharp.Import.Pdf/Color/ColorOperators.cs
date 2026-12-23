// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Import.Pdf.Content;
using PowerSharp.Import.Pdf.Document;
using PowerSharp.Import.Pdf.Syntax;

namespace PowerSharp.Import.Pdf.Color;

/// <summary>
/// The twelve color operators (ISO 32000-2 section 8.6.8, spec 31 FR-IMP-146): <c>CS</c>, <c>cs</c>, <c>SC</c>, <c>SCN</c>, <c>sc</c>, <c>scn</c>, <c>G</c>,
/// <c>g</c>, <c>RG</c>, <c>rg</c>, <c>K</c> and <c>k</c>. Components are moved into their ranges. An operator with the wrong number of components for the current
/// space, or with a missing space or pattern, changes nothing (PS3107).
/// </summary>
/// <param name="store">The store of the document.</param>
/// <param name="spaces">The color spaces of the document.</param>
internal sealed class ColorOperators(PdfObjectStore store, ColorSpaceReader spaces)
{
    private const int UncoloredPaintType = 2;

    /// <summary>Applies an operator.</summary>
    /// <param name="info">The operator.</param>
    /// <param name="operands">Its operands, which have the types of its signature.</param>
    /// <param name="state">The state to change.</param>
    /// <param name="resources">The resources of the content stream.</param>
    /// <param name="baseMatrix">The matrix from the default space of the page or form to page space, which patterns are relative to.</param>
    /// <returns><see langword="false"/> when the operator is not one of the twelve.</returns>
    public bool TryApply(PdfOperatorInfo info, ReadOnlySpan<ContentOperand> operands, GraphicsState state, PdfDictionary resources, in PdfMatrix baseMatrix)
    {
        ArgumentNullException.ThrowIfNull(info);
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(resources);
        bool stroke = info.Operator is PdfOperator.SetStrokeSpace or PdfOperator.SetStrokeColor or PdfOperator.SetStrokeColorExtended or PdfOperator.SetStrokeGray
            or PdfOperator.SetStrokeRgb or PdfOperator.SetStrokeCmyk;
        PdfColorSpace? space;
        PdfPaint? paint;
        switch (info.Operator)
        {
            case PdfOperator.SetStrokeSpace or PdfOperator.SetFillSpace:
                var name = (PdfName)operands[0].Value!;
                space = spaces.Read(name, resources);
                if (space is null)
                {
                    ContentParser.ReportSkipped(store.Guard, name.Text);
                    return true;
                }

                paint = Paint(space, space.CreateInitial());
                break;

            case PdfOperator.SetStrokeGray or PdfOperator.SetFillGray or PdfOperator.SetStrokeRgb or PdfOperator.SetFillRgb or PdfOperator.SetStrokeCmyk or PdfOperator.SetFillCmyk:
                space = spaces.Device(operands.Length, resources)!;
                paint = Paint(space, Components(operands));
                break;

            case PdfOperator.SetStrokeColor or PdfOperator.SetFillColor or PdfOperator.SetStrokeColorExtended or PdfOperator.SetFillColorExtended:
                space = stroke ? state.StrokeSpace : state.FillSpace;
                if (space is PatternSpace patterns)
                {
                    paint = ReadPattern(patterns, operands, resources, baseMatrix);
                }
                else
                {
                    paint = operands[^1].IsNumber && operands.Length == space.Components ? Paint(space, Components(operands)) : null;
                    if (paint is null)
                    {
                        ContentParser.ReportSkipped(store.Guard, info.Name);
                    }
                }

                if (paint is null)
                {
                    return true;
                }

                break;

            default:
                return false;
        }

        if (stroke)
        {
            state.StrokeSpace = space;
            state.Stroke = paint;
        }
        else
        {
            state.FillSpace = space;
            state.Fill = paint;
        }

        return true;
    }

    private static double[] Components(ReadOnlySpan<ContentOperand> operands)
    {
        double[] components = new double[operands.Length];
        for (int i = 0; i < components.Length; i++)
        {
            components[i] = operands[i].Number;
        }

        return components;
    }

    private static PdfPaint Paint(PdfColorSpace space, double[] components)
    {
        space.Clamp(components);
        return new PdfPaint(space.ToRgb(components), IsNone: space.PaintsNothing);
    }

    // The name of a pattern; the components in front of it are the color of an uncolored tiling pattern.
    private PdfPaint? ReadPattern(PatternSpace space, ReadOnlySpan<ContentOperand> operands, PdfDictionary resources, in PdfMatrix baseMatrix)
    {
        if (operands[^1].Value is not PdfName name)
        {
            ContentParser.ReportSkipped(store.Guard, "Pattern");
            return null;
        }

        PdfObject? value = XObjectDispatch.FindResource(store, resources, "Pattern"u8, name);
        PdfObject pattern = store.Resolve(value);
        PdfDictionary? dictionary = pattern.AsStream()?.Dictionary ?? pattern.AsDictionary();
        bool uncolored = store.Resolve(dictionary?.Get("PaintType"u8)).AsInteger() == UncoloredPaintType;
        if (dictionary is null || (uncolored && operands.Length - 1 != space.Components))
        {
            ContentParser.ReportSkipped(store.Guard, name.Text);
            return null;
        }

        PdfRgb color = PdfRgb.Black;
        if (uncolored && space.Underlying is { } underlying)
        {
            color = Paint(underlying, Components(operands[..^1])).Color;
        }

        return new PdfPaint(color, new PdfPattern(pattern, value as PdfReference, baseMatrix, color));
    }
}

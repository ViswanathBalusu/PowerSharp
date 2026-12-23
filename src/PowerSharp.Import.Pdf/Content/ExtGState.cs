// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Import.Pdf.Diagnostics;
using PowerSharp.Import.Pdf.Syntax;

namespace PowerSharp.Import.Pdf.Content;

/// <summary>
/// Applies the entries of graphics state parameter dictionaries (ISO 32000-2 section 8.4.5, spec 31 FR-IMP-124). Transfer functions, halftones, black generation,
/// undercolor removal, black point compensation and unknown entries are skipped silently; an entry with a wrong value is skipped with PS3104.
/// </summary>
internal static class ExtGState
{
    /// <summary>Applies a dictionary.</summary>
    /// <param name="dictionary">The dictionary.</param>
    /// <param name="state">The state to change.</param>
    /// <param name="store">The store of the document.</param>
    public static void Apply(PdfDictionary dictionary, GraphicsState state, PdfObjectStore store)
    {
        ArgumentNullException.ThrowIfNull(dictionary);
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(store);
        for (int i = 0; i < dictionary.Count; i++)
        {
            store.Guard.Tick();
            if (!TryApply(dictionary, dictionary.Keys[i].Text, store.Resolve(dictionary.Values[i]), state, store))
            {
                store.Guard.Aggregator?.Report(DiagnosticDescriptors.PdfSyntaxRecovered);
            }
        }
    }

    private static bool TryApply(PdfDictionary dictionary, string key, PdfObject value, GraphicsState state, PdfObjectStore store)
    {
        double? number = value.AsNumber();
        bool? flag = value.AsBoolean();
        switch (key)
        {
            case "LW" when number >= 0:
                state.LineWidth = number.Value;
                return true;

            case "LC" when number is 0 or 1 or 2:
                state.LineCap = (PdfLineCap)number.Value;
                return true;

            case "LJ" when number is 0 or 1 or 2:
                state.LineJoin = (PdfLineJoin)number.Value;
                return true;

            case "ML" when number > 0:
                state.MiterLimit = number.Value;
                return true;

            case "D" when value is PdfArray { Count: 2 } dash && store.Resolve(dash[0]) is PdfArray lengths && store.Resolve(dash[1]).AsNumber() is { } phase:
                state.Dash = StateValues.ReadDash(lengths, phase, store.Resolve, out bool recovered);
                return !recovered;

            case "RI" when value is PdfName intent:
                state.Intent = StateValues.ReadIntent(intent);
                return true;

            case "FL" when number is >= 0 and <= 100:
                state.Flatness = number.Value;
                return true;

            case "SA" when flag is not null:
                state.StrokeAdjustment = flag.Value;
                return true;

            case "BM" when value is PdfName or PdfArray:
                state.BlendMode = ReadBlendMode(value, store);
                return true;

            case "SMask" when value is PdfDictionary mask:
                state.SoftMask = new PdfSoftMask(mask, state.Matrix);
                return true;

            case "SMask" when value is PdfName none && none.Equals("None"u8):
                state.SoftMask = null;
                return true;

            case "CA" when number is not null:
                state.StrokeAlpha = Math.Clamp(number.Value, 0, 1);
                return true;

            case "ca" when number is not null:
                state.FillAlpha = Math.Clamp(number.Value, 0, 1);
                return true;

            case "AIS" when flag is not null:
                state.AlphaIsShape = flag.Value;
                return true;

            case "OP" when flag is not null:
                // Table 57: it is for areas too when there is no entry for them.
                state.StrokeOverprint = flag.Value;
                state.FillOverprint = dictionary.ContainsKey("op"u8) ? state.FillOverprint : flag.Value;
                return true;

            case "op" when flag is not null:
                state.FillOverprint = flag.Value;
                return true;

            case "OPM" when number is 0 or 1:
                state.OverprintMode = (int)number.Value;
                return true;

            case "Font" when value is PdfArray { Count: 2 } font && store.Resolve(font[0]) is PdfDictionary face && store.Resolve(font[1]).AsNumber() is { } size:
                state.Text = state.Text with { Font = face, FontReference = font[0] as PdfReference, FontSize = size };
                return true;

            case "LW" or "LC" or "LJ" or "ML" or "D" or "RI" or "FL" or "SA" or "BM" or "SMask" or "CA" or "ca" or "AIS" or "OP" or "op" or "OPM" or "Font":
                return value.IsNull;

            default:
                return true;
        }
    }

    // The first mode of an array that is known (section 8.4.5); Normal without one.
    private static PdfBlendMode ReadBlendMode(PdfObject value, PdfObjectStore store)
    {
        if (value is not PdfArray modes)
        {
            return value is PdfName name && TryParse(name, out PdfBlendMode single) ? single : PdfBlendMode.Normal;
        }

        foreach (PdfObject item in modes.Items)
        {
            store.Guard.Tick();
            if (store.Resolve(item) is PdfName name && TryParse(name, out PdfBlendMode mode))
            {
                return mode;
            }
        }

        return PdfBlendMode.Normal;
    }

    private static bool TryParse(PdfName name, out PdfBlendMode mode)
    {
        mode = PdfBlendMode.Normal;
        string text = name.Text;
        return text == "Compatible" || (Enum.IsDefined(typeof(PdfBlendMode), text) && Enum.TryParse(text, out mode));
    }
}

// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Import.Pdf.Color;
using PowerSharp.Import.Pdf.Color.Functions;
using PowerSharp.Import.Pdf.Content;
using PowerSharp.Import.Pdf.Diagnostics;
using PowerSharp.Import.Pdf.Document;
using PowerSharp.Import.Pdf.Syntax;

namespace PowerSharp.Import.Pdf.Paint;

/// <summary>What a soft mask is made from (ISO 32000-2 section 11.6.5.2).</summary>
/// <param name="Content">What the group of the mask paints, in the space of the marks that use the mask.</param>
/// <param name="IsLuminosity">Whether the luminosity of the group is the opacity; otherwise its own opacity is.</param>
/// <param name="Backdrop">The color behind the group of a luminosity mask, which also applies outside of the group.</param>
internal sealed record PdfMaskContent(PageContent Content, bool IsLuminosity, PdfRgb Backdrop)
{
    /// <summary>Gets the opacities for the 256 values that the mask can have, or <see langword="null"/> when they are the values themselves.</summary>
    public byte[]? Transfer { get; init; }
}

/// <summary>
/// Reads the soft masks that marks use (spec 31 FR-IMP-243). Alpha and blend modes come from the graphics state as they are
/// (<see cref="PageMark.Alpha"/>, <see cref="PageMark.BlendMode"/>). A transfer function <c>/TR</c> becomes a table;
/// one that cannot be read is ignored (PS3112).
/// </summary>
/// <param name="document">The document.</param>
/// <param name="interpreter">The interpreter.</param>
internal sealed class Transparency(PdfDocument document, ContentInterpreter interpreter)
{
    private readonly Dictionary<(PdfDictionary, PdfMatrix), PdfMaskContent?> _known = [];
    private readonly FunctionReader _functions = new(document.Store, document.Streams);

    /// <summary>Forgets the masks of a page.</summary>
    public void Clear()
    {
        _known.Clear();
    }

    /// <summary>Reads the content of a soft mask.</summary>
    /// <param name="mask">The mask.</param>
    /// <param name="resources">The resources of the page, for a group without its own.</param>
    /// <returns>The mask with its content, or <see langword="null"/>, no mask, when it cannot be used (PS3104).</returns>
    public PdfSoftMask? Resolve(PdfSoftMask mask, PdfDictionary resources)
    {
        ArgumentNullException.ThrowIfNull(mask);
        ArgumentNullException.ThrowIfNull(resources);
        if (mask.Content is not null)
        {
            return mask;
        }

        if (!_known.TryGetValue((mask.Definition, mask.Matrix), out PdfMaskContent? content))
        {
            content = Read(mask, resources);
            _known[(mask.Definition, mask.Matrix)] = content;
        }

        return content is null ? null : mask with { Content = content };
    }

    private PdfMaskContent? Read(PdfSoftMask mask, PdfDictionary resources)
    {
        PdfObjectStore store = document.Store;
        string? kind = store.Resolve(mask.Definition.Get("S"u8)).AsName()?.Text;
        if (kind is not ("Alpha" or "Luminosity") || store.Resolve(mask.Definition.Get("G"u8)).AsStream() is not { } stream)
        {
            store.Guard.Aggregator?.Report(DiagnosticDescriptors.PdfSyntaxRecovered);
            return null;
        }

        var form = PdfFormXObject.Read(stream, resources, store);
        bool luminosity = kind == "Luminosity";
        PageContent? content = interpreter.InterpretForm(form, new GraphicsState { Matrix = mask.Matrix });
        return content is null ? null : new PdfMaskContent(content, luminosity, luminosity ? ReadBackdrop(mask.Definition, form, resources) : PdfRgb.Black)
        {
            Transfer = ReadTransfer(mask.Definition.Get("TR"u8)),
        };
    }

    private byte[]? ReadTransfer(PdfObject? value)
    {
        PdfObjectStore store = document.Store;
        PdfObject transfer = store.Resolve(value);
        if (transfer.IsNull || transfer.AsName()?.Equals("Identity"u8) == true)
        {
            return null;
        }

        if (_functions.Read(value) is not { InputCount: 1, OutputCount: 1 } function)
        {
            store.Guard.Aggregator?.Report(DiagnosticDescriptors.PdfTransparencyApproximated);
            return null;
        }

        byte[] table = new byte[256];
        Span<double> output = stackalloc double[1];
        for (int i = 0; i < table.Length; i++)
        {
            function.Evaluate([i / 255.0], output);
            table[i] = (byte)Math.Round(Math.Clamp(output[0], 0, 1) * 255);
        }

        return table;
    }

    // Black without /BC, whatever the color space.
    private PdfRgb ReadBackdrop(PdfDictionary definition, PdfFormXObject form, PdfDictionary resources)
    {
        PdfObjectStore store = document.Store;
        if (PdfNumbers.Read(definition.Get("BC"u8), store.Resolve) is not { } components)
        {
            return PdfRgb.Black;
        }

        PdfColorSpace? space = interpreter.Spaces.Read(form.Group?.ColorSpace, resources) ?? interpreter.Spaces.Device(components.Length);
        if (space is null || space.Kind == PdfColorSpaceKind.Pattern || space.Components != components.Length)
        {
            store.Guard.Aggregator?.Report(DiagnosticDescriptors.PdfSyntaxRecovered);
            return PdfRgb.Black;
        }

        space.Clamp(components);
        return space.ToRgb(components);
    }
}

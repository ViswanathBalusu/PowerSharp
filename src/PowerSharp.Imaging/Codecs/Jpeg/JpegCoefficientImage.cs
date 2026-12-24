// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Imaging.Codecs.Jpeg;

/// <summary>A component of a <see cref="JpegCoefficientImage"/>.</summary>
/// <param name="Id">The identifier in the frame header.</param>
/// <param name="Horizontal">The horizontal sampling factor.</param>
/// <param name="Vertical">The vertical sampling factor.</param>
/// <param name="QuantizationSlot">The slot of its quantization table, 0 to 3.</param>
/// <param name="HuffmanSlot">The slot of its DC and AC tables, 0 or 1.</param>
internal readonly record struct JpegCoefficientComponent(byte Id, int Horizontal, int Vertical, int QuantizationSlot, int HuffmanSlot);

/// <summary>Gives a row of the quantized coefficients of a component: 64 values in zigzag order for each block, with the blocks that pad the last MCU.</summary>
/// <param name="component">The index of the component.</param>
/// <param name="row">The row of blocks.</param>
/// <returns>The coefficients.</returns>
internal delegate ReadOnlySpan<short> JpegCoefficientRows(int component, int row);

/// <summary>An image as its quantized DCT coefficients: what <see cref="JpegProgressiveEncoder"/> writes without another transform.</summary>
internal sealed class JpegCoefficientImage
{
    private readonly JpegCoefficientComponent[] _components;
    private readonly ushort[]?[] _quantization;
    private readonly JpegCoefficientRows _rows;
    private readonly int _maxHorizontal = 1;
    private readonly int _maxVertical = 1;

    /// <summary>Initializes the image.</summary>
    /// <param name="width">The width in pixels, 1 to 65,535.</param>
    /// <param name="height">The height in pixels, 1 to 65,535.</param>
    /// <param name="components">The components: 1, 3 or 4.</param>
    /// <param name="quantization">The quantization tables by slot, in zigzag order; <see langword="null"/> for a slot that no component names.</param>
    /// <param name="rows">Gives the coefficients.</param>
    internal JpegCoefficientImage(int width, int height, JpegCoefficientComponent[] components, ushort[]?[] quantization, JpegCoefficientRows rows)
    {
        Width = width;
        Height = height;
        _components = components;
        _quantization = quantization;
        _rows = rows;
        foreach (JpegCoefficientComponent component in components)
        {
            _maxHorizontal = Math.Max(_maxHorizontal, component.Horizontal);
            _maxVertical = Math.Max(_maxVertical, component.Vertical);
        }

        McusPerLine = CeilingDivide(width, 8 * _maxHorizontal);
        McusPerColumn = CeilingDivide(height, 8 * _maxVertical);
    }

    /// <summary>Gets the width in pixels.</summary>
    internal int Width { get; }

    /// <summary>Gets the height in pixels.</summary>
    internal int Height { get; }

    /// <summary>Gets the MCUs of a row of an interleaved scan.</summary>
    internal int McusPerLine { get; }

    /// <summary>Gets the MCU rows of an interleaved scan.</summary>
    internal int McusPerColumn { get; }

    /// <summary>Gets the components.</summary>
    internal ReadOnlySpan<JpegCoefficientComponent> Components => _components;

    /// <summary>Gets the quantization tables by slot.</summary>
    internal ReadOnlySpan<ushort[]?> Quantization => _quantization;

    /// <summary>Gets the blocks of a component that a scan of this component alone codes (T.81 A.2.2).</summary>
    /// <param name="component">The index of the component.</param>
    /// <returns>The blocks of a row and the rows.</returns>
    internal (int PerLine, int Rows) GetBlocks(int component)
    {
        JpegCoefficientComponent item = _components[component];
        return (CeilingDivide(CeilingDivide(Width * item.Horizontal, _maxHorizontal), 8), CeilingDivide(CeilingDivide(Height * item.Vertical, _maxVertical), 8));
    }

    /// <summary>Gets a row of coefficients.</summary>
    /// <param name="component">The index of the component.</param>
    /// <param name="row">The row of blocks.</param>
    /// <returns>The coefficients.</returns>
    internal ReadOnlySpan<short> GetRow(int component, int row)
    {
        return _rows(component, row);
    }

    private static int CeilingDivide(int value, int divisor)
    {
        return (value + divisor - 1) / divisor;
    }
}

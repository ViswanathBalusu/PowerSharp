// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Numerics;

namespace PowerSharp.Export.Svg.Emf;

/// <summary>A GDI object that the export creates and selects.</summary>
internal enum EmfGdiObjectKind
{
    Brush,
    Pen,
    Font,
}

/// <summary>
/// Writes the graphics state of both record sets (spec 29 FR-SVG-115, FR-SVG-116, FR-SVG-130, SR-SVG-040): the coordinate systems, nested transforms, and the objects
/// and settings of the GDI device context, which are written when they change only.
/// </summary>
/// <remarks>
/// <para>
/// <b>Logical units.</b> GDI coordinates are integers in the space that the transforms around them span. On the page a unit is 1/20 point. Inside a transform that
/// enlarges, 1/20 of a unit would be a large step on the page, and inside one that shrinks the numbers could leave the range of GDI; so each transform scope has
/// units of its own, 20 times a power of two per unit of its space, and the matrix in the record converts between them. A coordinate is thus never more than
/// 0.025 points off on the page (RR-SVG-011).
/// </para>
/// <para>
/// <b>Objects.</b> A brush, pen or font stays selected until another is needed. It is deleted when it is not selected any more: at once, or, when a saved
/// state has it, never before the restore that ends the scope it was made in.
/// </para>
/// </remarks>
internal sealed class EmfStateWriter
{
    /// <summary>The largest coordinate that is written; GDI has 27 bits and a sign for device coordinates.</summary>
    public const int MaxCoordinate = (1 << 27) - 1;

    private const uint NullBrush = 0x80000005;
    private const uint NullPen = 0x80000008;
    private const uint SystemFont = 0x8000000D;
    private static readonly uint[] s_stock = [NullBrush, NullPen, SystemFont];

    private readonly EmfRecordWriter _writer;
    private readonly EmfPlusCommentWriter? _plus;
    private readonly bool _gdi;
    private readonly Stack<State> _saved = [];
    private State _state = State.Initial;

    /// <summary>Creates a writer.</summary>
    /// <param name="writer">Receives GDI records.</param>
    /// <param name="plus">Receives EMF+ records, or <see langword="null"/> for a file without them.</param>
    /// <param name="gdi">Whether GDI records are written.</param>
    public EmfStateWriter(EmfRecordWriter writer, EmfPlusCommentWriter? plus, bool gdi)
    {
        ArgumentNullException.ThrowIfNull(writer);
        _writer = writer;
        _plus = plus;
        _gdi = gdi;
    }

    /// <summary>Gets the matrix from the current space to the page, in points.</summary>
    public Matrix3x2 ToPage => _state.ToPage;

    /// <summary>Gets the logical units of GDI in a unit of the current space.</summary>
    public double Units => _state.Units;

    /// <summary>Gets the number of open scopes.</summary>
    public int Depth => _saved.Count;

    /// <summary>Writes the coordinate systems: 1440 logical units per inch on a page in pixels for GDI, points for EMF+.</summary>
    /// <param name="device">The page and the reference device.</param>
    public void Start(EmfDevice device)
    {
        if (_gdi)
        {
            const uint Anisotropic = 8;
            const uint Transparent = 1;
            _writer.Write(EmfRecordType.SetMapMode, Anisotropic);

            // Whole inches that hold the page, so that the ratio of both extents is exact.
            int inchesX = Inches(device.Size.Width);
            int inchesY = Inches(device.Size.Height);
            Extent(EmfRecordType.SetWindowExtEx, inchesX * 72 * EmfDevice.UnitsPerPoint, inchesY * 72 * EmfDevice.UnitsPerPoint);
            Extent(EmfRecordType.SetViewportExtEx, inchesX * device.Dpi, inchesY * device.Dpi);
            _writer.Write(EmfRecordType.SetBkMode, Transparent);
            _writer.Write(EmfRecordType.SetPolyFillMode, State.Alternate);
            SetMiterLimit(State.DefaultMiterLimit, force: true);

            // Pictures are smaller on most devices than their pixels, which are averaged and not left out; the mode needs a brush origin.
            const uint Halftone = 4;
            _writer.Write(EmfRecordType.SetStretchBltMode, Halftone);
            Extent(EmfRecordType.SetBrushOrgEx, 0, 0);
        }

        if (_plus is not null)
        {
            const ushort UnitPoint = 3;
            _plus.Begin(EmfPlusRecordType.SetPageTransform, UnitPoint).F32(1f);
            _plus.End();
        }
    }

    /// <summary>Deletes the objects that are left.</summary>
    public void Finish()
    {
        if (_saved.Count != 0)
        {
            throw new InvalidOperationException("A scope is still open.");
        }

        for (int kind = 0; kind < s_stock.Length; kind++)
        {
            if (_state.Objects[kind] is { } last)
            {
                _writer.Write(EmfRecordType.SelectObject, s_stock[kind]);
                _writer.DeleteObject(last.Handle);
                _state.Objects[kind] = null;
            }
        }
    }

    /// <summary>Saves the state of both record sets.</summary>
    public void Save()
    {
        SavePlus();
        SaveGdi();
        _saved.Push(_state);
        _state = _state.Clone();
    }

    /// <summary>Restores the state that <see cref="Save"/> saved.</summary>
    public void Restore()
    {
        State inner = _state;
        _state = _saved.Pop();
        _plus?.Write(EmfPlusRecordType.Restore, 0, (uint)_saved.Count);
        if (!_gdi)
        {
            return;
        }

        _writer.Write(EmfRecordType.RestoreDc, unchecked((uint)-1));
        for (int kind = 0; kind < s_stock.Length; kind++)
        {
            if (inner.Objects[kind] is { } last && last.Level > _saved.Count)
            {
                _writer.DeleteObject(last.Handle);
            }
        }
    }

    /// <summary>Opens a scope with a transform that applies before the current one.</summary>
    /// <param name="transform">The matrix from the space inside to the current space.</param>
    public void PushTransform(Matrix3x2 transform)
    {
        Save();
        double outer = _state.Units;
        _state.ToPage = transform * _state.ToPage;
        _state.Units = UnitsFor(_state.ToPage);
        if (_plus is not null)
        {
            _plus.Begin(EmfPlusRecordType.MultiplyWorldTransform).Matrix(transform);
            _plus.End();
        }

        if (_gdi)
        {
            ModifyWorld(Scaled(transform, 1.0 / _state.Units, outer));
        }
    }

    /// <summary>Applies a matrix in the GDI records only; the caller saved the device context.</summary>
    /// <param name="transform">The matrix from logical units to the current logical units.</param>
    public void ModifyWorld(Matrix3x2 transform)
    {
        const uint LeftMultiply = 2;
        EmfBuffer data = _writer.Begin(EmfRecordType.ModifyWorldTransform);
        data.Matrix(transform);
        data.U32(LeftMultiply);
        _writer.End();
    }

    /// <summary>Saves the state of GDI for one operation; no object may be selected before <see cref="EndGdi"/>.</summary>
    public void BeginGdi()
    {
        SaveGdi();
    }

    /// <summary>Ends what <see cref="BeginGdi"/> began.</summary>
    /// <param name="fillMode">The fill mode that was current.</param>
    public void EndGdi(uint fillMode)
    {
        _writer.Write(EmfRecordType.RestoreDc, unchecked((uint)-1));
        _state.FillMode = fillMode;
    }

    /// <summary>Gets the current fill mode of GDI.</summary>
    public uint FillMode => _state.FillMode;

    /// <summary>Sets the fill mode of GDI.</summary>
    /// <param name="nonZero">Whether it is the nonzero (winding) rule.</param>
    public void SetFillMode(bool nonZero)
    {
        uint mode = nonZero ? State.Winding : State.Alternate;
        if (_state.FillMode != mode)
        {
            _state.FillMode = mode;
            _writer.Write(EmfRecordType.SetPolyFillMode, mode);
        }
    }

    /// <summary>Sets the miter limit of GDI pens.</summary>
    /// <param name="limit">The limit, at least 1.</param>
    /// <param name="force">Whether it is written although it is set.</param>
    public void SetMiterLimit(float limit, bool force = false)
    {
        if (_state.MiterLimit != limit || force)
        {
            _state.MiterLimit = limit;

            // [MS-EMF] section 2.3.11.21 has an integer; its note says that Windows takes the bits of a single-precision number, which is what players read.
            _writer.Begin(EmfRecordType.SetMiterLimit).F32(limit);
            _writer.End();
        }
    }

    /// <summary>Sets the interpolation of EMF+ images.</summary>
    /// <param name="mode">The mode ([MS-EMFPLUS] section 2.1.1.16).</param>
    public void SetInterpolation(byte mode)
    {
        if (_plus is not null && _state.Interpolation != mode)
        {
            _state.Interpolation = mode;
            _plus.Write(EmfPlusRecordType.SetInterpolationMode, mode);
        }
    }

    /// <summary>Sets where EMF+ takes the colors of pixels from.</summary>
    /// <param name="half">
    /// Whether it is the middle of the pixels, which pictures and textures need: without it they are drawn half of one of their own pixels too far to the upper
    /// left. PowerPoint moves everything drawn with it by half a pixel of the reference device, so shapes are drawn without it (both measured, FR-SVG-132).
    /// </param>
    /// <param name="force">Whether it is written although it is set.</param>
    public void SetPixelOffset(bool half, bool force = false)
    {
        const byte None = 3;
        const byte Half = 4;
        if (_plus is not null && (_state.IsPixelOffset != half || force))
        {
            _state.IsPixelOffset = half;
            _plus.Write(EmfPlusRecordType.SetPixelOffsetMode, half ? Half : None);
        }
    }

    /// <summary>Selects a GDI object and creates it when it is not the current one.</summary>
    /// <param name="kind">The kind.</param>
    /// <param name="create">The record that creates it.</param>
    /// <param name="content">The data of the record after the handle.</param>
    public void Select(EmfGdiObjectKind kind, EmfRecordType create, ReadOnlySpan<byte> content)
    {
        GdiObject? old = _state.Objects[(int)kind];
        if (old is not null && old.Create == create && content.SequenceEqual(old.Content))
        {
            return;
        }

        uint handle = _writer.TakeHandle();
        EmfBuffer data = _writer.Begin(create);
        data.U32(handle);
        data.Bytes(content);
        _writer.End();
        _writer.Write(EmfRecordType.SelectObject, handle);
        if (old is not null && old.Level == _saved.Count)
        {
            _writer.DeleteObject(old.Handle);
        }

        _state.Objects[(int)kind] = new GdiObject(create, content.ToArray(), handle, _saved.Count);
    }

    /// <summary>Selects a solid brush.</summary>
    /// <param name="color">The color as COLORREF.</param>
    public void SelectBrush(uint color)
    {
        // BS_SOLID, the color, no hatch.
        Span<byte> content = stackalloc byte[12];
        content.Clear();
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(content[4..], color);
        Select(EmfGdiObjectKind.Brush, EmfRecordType.CreateBrushIndirect, content);
    }

    /// <summary>Converts a coordinate to logical units.</summary>
    /// <param name="value">The coordinate in the current space.</param>
    /// <returns>The nearest integer in the range of GDI.</returns>
    public int ToUnits(double value)
    {
        double units = Math.Round(value * _state.Units, MidpointRounding.AwayFromZero);
        return double.IsNaN(units) ? 0 : (int)Math.Clamp(units, -MaxCoordinate, MaxCoordinate);
    }

    /// <summary>Gets a matrix from logical units of one size to those of another.</summary>
    /// <param name="matrix">The matrix between the spaces.</param>
    /// <param name="inner">What a logical unit is in the inner space.</param>
    /// <param name="outer">The logical units of the outer space.</param>
    /// <returns>The matrix.</returns>
    public static Matrix3x2 Scaled(Matrix3x2 matrix, double inner, double outer)
    {
        double linear = inner * outer;
        return new Matrix3x2(
            (float)(matrix.M11 * linear), (float)(matrix.M12 * linear), (float)(matrix.M21 * linear), (float)(matrix.M22 * linear), (float)(matrix.M31 * outer), (float)(matrix.M32 * outer));
    }

    private static double UnitsFor(Matrix3x2 toPage)
    {
        double x = Math.Sqrt(((double)toPage.M11 * toPage.M11) + ((double)toPage.M12 * toPage.M12));
        double y = Math.Sqrt(((double)toPage.M21 * toPage.M21) + ((double)toPage.M22 * toPage.M22));

        // A matrix with rounding errors in its last digits is not an enlargement.
        double scale = Math.Max(x, y) * (1 - 1e-5);
        return scale > 0 && double.IsFinite(scale)
            ? EmfDevice.UnitsPerPoint * Math.ScaleB(1.0, Math.Clamp(Math.ILogB(scale) + (Math.ScaleB(1.0, Math.ILogB(scale)) < scale ? 1 : 0), -40, 40))
            : EmfDevice.UnitsPerPoint;
    }

    private static int Inches(float points)
    {
        return Math.Max(1, (int)Math.Ceiling((points / 72.0) - 1e-6));
    }

    private void Extent(EmfRecordType type, int x, int y)
    {
        EmfBuffer data = _writer.Begin(type);
        data.I32(x);
        data.I32(y);
        _writer.End();
    }

    /// <summary>Saves the state of EMF+ for one operation.</summary>
    public void SavePlus()
    {
        _plus?.Write(EmfPlusRecordType.Save, 0, (uint)_saved.Count);
    }

    /// <summary>Ends what <see cref="SavePlus"/> began.</summary>
    public void RestorePlus()
    {
        _plus?.Write(EmfPlusRecordType.Restore, 0, (uint)_saved.Count);
    }

    private void SaveGdi()
    {
        if (_gdi)
        {
            _writer.Write(EmfRecordType.SaveDc);
        }
    }

    private sealed record GdiObject(EmfRecordType Create, byte[] Content, uint Handle, int Level);

    private sealed class State
    {
        public const uint Alternate = 1;
        public const uint Winding = 2;
        public const float DefaultMiterLimit = 10f;

        public static State Initial => new() { ToPage = Matrix3x2.Identity, Units = EmfDevice.UnitsPerPoint, FillMode = Alternate, MiterLimit = DefaultMiterLimit };

        public Matrix3x2 ToPage { get; set; }

        public double Units { get; set; }

        public uint FillMode { get; set; }

        public float MiterLimit { get; set; }

        public byte Interpolation { get; set; }

        public bool IsPixelOffset { get; set; }

        public GdiObject?[] Objects { get; private init; } = new GdiObject?[3];

        public State Clone()
        {
            return new State { ToPage = ToPage, Units = Units, FillMode = FillMode, MiterLimit = MiterLimit, Interpolation = Interpolation, IsPixelOffset = IsPixelOffset, Objects = [.. Objects] };
        }
    }
}

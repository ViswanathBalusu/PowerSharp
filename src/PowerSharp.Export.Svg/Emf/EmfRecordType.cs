// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Export.Svg.Emf;

/// <summary>The records of an enhanced metafile that the export writes ([MS-EMF] section 2.1.1).</summary>
internal enum EmfRecordType : uint
{
    Header = 1,
    PolyBezierTo = 5,
    PolyLineTo = 6,
    SetWindowExtEx = 9,
    SetViewportExtEx = 11,
    SetBrushOrgEx = 13,
    Eof = 14,
    SetMapMode = 17,
    SetBkMode = 18,
    SetPolyFillMode = 19,
    SetStretchBltMode = 21,
    SetTextAlign = 22,
    SetTextColor = 24,
    MoveToEx = 27,
    SaveDc = 33,
    RestoreDc = 34,
    ModifyWorldTransform = 36,
    SelectObject = 37,
    CreateBrushIndirect = 39,
    DeleteObject = 40,
    SetMiterLimit = 58,
    BeginPath = 59,
    EndPath = 60,
    CloseFigure = 61,
    FillPath = 62,
    StrokePath = 64,
    SelectClipPath = 67,
    Comment = 70,
    StretchDibits = 81,
    ExtCreateFontIndirectW = 82,
    ExtTextOutW = 84,
    ExtCreatePen = 95,
    AlphaBlend = 114,
}

/// <summary>The records of the EMF+ extensions that the export writes ([MS-EMFPLUS] section 2.1.1.1).</summary>
internal enum EmfPlusRecordType : ushort
{
    Header = 0x4001,
    EndOfFile = 0x4002,
    Object = 0x4008,
    FillPath = 0x4014,
    DrawPath = 0x4015,
    DrawImagePoints = 0x401B,
    SetAntiAliasMode = 0x401E,
    SetTextRenderingHint = 0x401F,
    SetInterpolationMode = 0x4021,
    SetPixelOffsetMode = 0x4022,
    SetCompositingQuality = 0x4024,
    Save = 0x4025,
    Restore = 0x4026,
    MultiplyWorldTransform = 0x402C,
    SetPageTransform = 0x4030,
    SetClipPath = 0x4033,
    DrawDriverString = 0x4036,
}

/// <summary>The kinds of objects of the EMF+ object table ([MS-EMFPLUS] section 2.1.1.22).</summary>
internal enum EmfPlusObjectType : byte
{
    Brush = 1,
    Pen = 2,
    Path = 3,
    Image = 5,
    Font = 6,
    ImageAttributes = 8,
}

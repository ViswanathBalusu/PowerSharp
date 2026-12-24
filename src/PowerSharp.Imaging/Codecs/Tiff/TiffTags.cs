// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Imaging.Codecs.Tiff;

/// <summary>The tags, field types and compression numbers of TIFF 6.0 and BigTIFF that this library uses.</summary>
internal static class TiffTags
{
    internal const int NewSubfileType = 254;
    internal const int ImageWidth = 256;
    internal const int ImageLength = 257;
    internal const int BitsPerSample = 258;
    internal const int Compression = 259;
    internal const int Photometric = 262;
    internal const int FillOrder = 266;
    internal const int StripOffsets = 273;
    internal const int Orientation = 274;
    internal const int SamplesPerPixel = 277;
    internal const int RowsPerStrip = 278;
    internal const int StripByteCounts = 279;
    internal const int XResolution = 282;
    internal const int YResolution = 283;
    internal const int PlanarConfiguration = 284;
    internal const int PageName = 285;
    internal const int T4Options = 292;
    internal const int T6Options = 293;
    internal const int ResolutionUnit = 296;
    internal const int PageNumber = 297;
    internal const int Software = 305;
    internal const int Predictor = 317;
    internal const int ColorMap = 320;
    internal const int TileWidth = 322;
    internal const int TileLength = 323;
    internal const int TileOffsets = 324;
    internal const int TileByteCounts = 325;
    internal const int InkSet = 332;
    internal const int ExtraSamples = 338;
    internal const int SampleFormat = 339;
    internal const int SMinSampleValue = 340;
    internal const int SMaxSampleValue = 341;
    internal const int JpegTables = 347;
    internal const int YCbCrCoefficients = 529;
    internal const int YCbCrSubSampling = 530;
    internal const int ReferenceBlackWhite = 532;
    internal const int IccProfile = 34675;

    internal const int TypeByte = 1;
    internal const int TypeAscii = 2;
    internal const int TypeShort = 3;
    internal const int TypeLong = 4;
    internal const int TypeRational = 5;
    internal const int TypeUndefined = 7;
    internal const int TypeLong8 = 16;

    internal const int CompressionNone = 1;
    internal const int CompressionCcittRle = 2;
    internal const int CompressionGroup3 = 3;
    internal const int CompressionGroup4 = 4;
    internal const int CompressionLzw = 5;
    internal const int CompressionJpeg = 7;
    internal const int CompressionDeflate = 8;
    internal const int CompressionPackBits = 32773;
    internal const int CompressionOldDeflate = 32946;
}

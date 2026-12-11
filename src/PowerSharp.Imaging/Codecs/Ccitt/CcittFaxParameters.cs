// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Imaging;

/// <summary>
/// The parameters of a bare CCITT Group 3 or Group 4 stream for <see cref="CcittFax"/>, with the meaning of the parameters of the same
/// names of the ISO 32000-2 section 7.4.6 <c>CCITTFaxDecode</c> filter, and the two parameters that TIFF needs (spec 14 section 3.5,
/// FR-IMG-345 to FR-IMG-347, FR-IMG-350). The defaults are those of the filter.
/// </summary>
/// <remarks>
/// The values are checked when they are used: <see cref="CcittFax.Decode"/>
/// rejects a <see cref="Columns"/> outside 1 to the dimension limit, a negative <see cref="Rows"/> and a negative
/// <see cref="DamagedRowsBeforeError"/> with <see cref="System.ArgumentOutOfRangeException"/>.
/// </remarks>
/// <param name="K">Below 0: Group 4 (T.6); 0: Group 3 one-dimensional (T.4 MH); above 0: Group 3 mixed one- and two-dimensional (T.4 MR).</param>
/// <param name="Columns">The width of a row in pixels, from 1 to the largest dimension of the image limits.</param>
/// <param name="Rows">The number of rows; 0 means until the end of the data or of the block.</param>
/// <param name="EncodedByteAlign">True when every encoded row starts on a byte boundary.</param>
/// <param name="BlackIs1">
/// True when the caller wants 1 for black pixels; the decoder keeps 1 = black in <see cref="Bitonal.Rows"/> and the caller passes this
/// value to <see cref="Bitonal.CopyRows"/>.
/// </param>
/// <param name="EndOfBlock">True when the end-of-block pattern (RTC or EOFB) ends the data; false reads exactly <paramref name="Rows"/> rows.</param>
/// <param name="EndOfLine">True when an EOL must come before every row (Group 3); false accepts one but does not need one.</param>
/// <param name="DamagedRowsBeforeError">
/// The number of damaged rows that are tolerated, each replaced by the row before it and reported with PS1402; one more ends the
/// decode with the rows so far.
/// </param>
/// <param name="ByteAlignedRowsWithoutEol">True for modified Huffman rows (TIFF compression 2): byte-aligned rows with neither EOL nor RTC.</param>
/// <param name="LeastSignificantBitFirst">True when the bits of each byte are read from the least significant end (TIFF FillOrder 2).</param>
public sealed record CcittFaxParameters(
    int K = 0,
    int Columns = 1728,
    int Rows = 0,
    bool EncodedByteAlign = false,
    bool BlackIs1 = false,
    bool EndOfBlock = true,
    bool EndOfLine = false,
    int DamagedRowsBeforeError = 0,
    bool ByteAlignedRowsWithoutEol = false,
    bool LeastSignificantBitFirst = false);

// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Imaging.Codecs.Jpeg;

/// <summary>
/// Asks the JPEG decoder for the samples of the PDF <c>DCTDecode</c> filter (ISO 32000-2 section 7.4.8, spec 31 FR-IMP-067) instead of pixels: one, three
/// or four components as the frame has them, with CMYK values as the stream stores them. The <c>/Decode</c> array of the image says how to read those.
/// </summary>
/// <param name="ColorTransform">
/// The <c>/ColorTransform</c> parameter: <see langword="true"/> for 1, <see langword="false"/> for 0, <see langword="null"/> when it is absent. An Adobe
/// APP14 segment of the stream wins over it.
/// </param>
internal sealed record JpegSampleRequest(bool? ColorTransform);

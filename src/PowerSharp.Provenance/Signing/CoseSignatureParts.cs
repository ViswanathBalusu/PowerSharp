// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Provenance.Cbor;

namespace PowerSharp.Provenance.Signing;

/// <summary>
/// The signed parts of a detached COSE_Sign1 claim signature: the protected header, the signature and, when a
/// time-stamp client was configured, the time-stamp token. The unprotected header is not signed, so the encoding can add
/// padding to it after signing and time-stamping without invalidating either.
/// </summary>
internal sealed class CoseSignatureParts
{
    /// <summary>The unprotected header label of a version 2 time-stamp.</summary>
    public const string TimestampLabel = "sigTst2";

    /// <summary>The unprotected header label of padding.</summary>
    public const string PadLabel = "pad";

    public CoseSignatureParts(byte[] protectedHeader, byte[] signature, byte[]? timestampToken)
    {
        ProtectedHeader = protectedHeader;
        Signature = signature;
        TimestampToken = timestampToken;
    }

    public byte[] ProtectedHeader { get; }

    public byte[] Signature { get; }

    public byte[]? TimestampToken { get; }

    /// <summary>
    /// Gets the size of the unprotected-header entry that holds <paramref name="padLength"/> zero bytes: the text key
    /// <c>pad</c> (4 bytes) and the byte string.
    /// </summary>
    public static long GetPadEntrySize(long padLength)
    {
        return 4 + padLength + GetByteStringHeaderSize(padLength);
    }

    /// <summary>
    /// Finds the pad length whose entry is exactly <paramref name="extra"/> bytes. Entry sizes skip values where the
    /// CBOR length prefix grows (a 24-byte pad takes 26 bytes, so no pad takes 25), and no entry is smaller than 5 bytes.
    /// </summary>
    public static bool TryGetPadLength(long extra, out int padLength)
    {
        // The header takes 1, 2, 3 or 5 bytes for lengths below 24, 256, 65536 and 2^32.
        ReadOnlySpan<(int Header, long Min, long Max)> bands = [(1, 0, 23), (2, 24, 255), (3, 256, 65535), (5, 65536, int.MaxValue)];
        foreach ((int header, long min, long max) in bands)
        {
            long candidate = extra - 4 - header;
            if (candidate >= min && candidate <= max)
            {
                padLength = (int)candidate;
                return true;
            }
        }

        padLength = 0;
        return false;
    }

    /// <summary>Encodes the tagged COSE_Sign1 with a null payload.</summary>
    /// <param name="padLength">The length of a zero-filled <c>pad</c> entry in the unprotected header, or -1 for none.</param>
    public byte[] Encode(int padLength = -1)
    {
        List<KeyValuePair<string, CborValue>> unprotectedEntries = [];
        if (padLength >= 0)
        {
            unprotectedEntries.Add(new(PadLabel, CborValue.FromByteString(new byte[padLength])));
        }

        if (TimestampToken is not null)
        {
            // tstContainer = { "tstTokens": [1* tstToken] }, tstToken = { "val": bstr } (C2PA, "Storing the time-stamp").
            var token = CborValue.CreateTextMap([new("val", CborValue.FromByteString(TimestampToken))]);
            var container = CborValue.CreateTextMap([new("tstTokens", CborValue.CreateArray([token]))]);
            unprotectedEntries.Add(new(TimestampLabel, container));
        }

        return CborCodec.Encode(
            CborValue.CreateTag(
                CoseSign1.Tag,
                CborValue.CreateArray(
                [
                    CborValue.FromByteString(ProtectedHeader),
                    CborValue.CreateTextMap(unprotectedEntries),
                    CborValue.Null,
                    CborValue.FromByteString(Signature),
                ])));
    }

    private static int GetByteStringHeaderSize(long length)
    {
        return length switch
        {
            < 24 => 1,
            < 256 => 2,
            < 65536 => 3,
            < 4294967296L => 5,
            _ => 9,
        };
    }
}

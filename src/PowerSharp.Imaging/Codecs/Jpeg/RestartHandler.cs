// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Imaging.Codecs.Jpeg;

/// <summary>What <see cref="RestartHandler.Resynchronize"/> found at the end of a restart interval.</summary>
/// <param name="LostIntervals">The intervals that have no data and stay undecoded, before the one the reader is now at.</param>
/// <param name="Damaged"><see langword="true"/> when the data was not as T.81 requires there: PS1402.</param>
/// <param name="EndOfData"><see langword="true"/> when no data is left for any further interval of the scan.</param>
internal readonly record struct RestartResult(int LostIntervals, bool Damaged, bool EndOfData);

/// <summary>
/// Moves the bit reader of a scan from one restart interval to the next (ITU-T T.81 B.2.1, E.2.4, F.2.2.5; FR-IMG-254): the decoder
/// resets its DC predictors (and, in progressive scans, its EOB run) at each interval, and the handler finds where the data of that
/// interval starts. When the markers are missing, out of sequence or the interval before was corrupt, it resynchronizes and says so, and
/// the decoder reports PS1402.
/// </summary>
/// <remarks>
/// <para>
/// The marker expected before interval <c>i</c> (counted from 0 in the scan) is RST<c>(i − 1) mod 8</c>. At the end of an interval the
/// reader is aligned to the next byte (the padding bits of F.1.2.3 are dropped), then:
/// </para>
/// <list type="number">
/// <item><description>
/// <b>The expected marker follows.</b> The reader starts after it: the normal case.
/// </description></item>
/// <item><description>
/// <b>Data follows</b> (an interval that decoded without error but did not use all of its data). When the next restart marker in the
/// scan is the expected one, the surplus bytes are skipped and the reader starts after the marker. Otherwise the expected marker is
/// missing and the data that follows is that of the next interval, so decoding goes on from there (the encoder reset its predictors at
/// the boundary all the same).
/// </description></item>
/// <item><description>
/// <b>Another restart marker follows</b>, directly or after the data of a corrupt interval. When it is 1 to 5 numbers ahead of the
/// expected one, the markers in between are missing with their data: those intervals are lost (they stay mid-gray) and the reader starts
/// after the marker found. When it is 1 or 2 numbers behind, it is a stray marker: it is skipped and the search goes on.
/// </description></item>
/// <item><description>
/// <b>The data ends</b> (no further restart marker): the intervals left have no data. After a corrupt interval this is also what happens
/// when no marker follows.
/// </description></item>
/// </list>
/// <para>
/// Every case but the first is damage. The search only moves forward through the data of the scan, so the work is linear in it.
/// </para>
/// </remarks>
internal static class RestartHandler
{
    private const int MarkerCount = 8;
    private const int MostMissingMarkers = 5;

    /// <summary>Finds where the next restart interval starts and positions the reader there.</summary>
    /// <param name="reader">The reader, at the end of the interval just decoded.</param>
    /// <param name="expected">The number of the restart marker that should follow, 0 to 7.</param>
    /// <param name="corrupt"><see langword="true"/> when the interval just decoded stopped at corrupt data, so what follows it cannot be its data.</param>
    /// <returns>Where the reader is now.</returns>
    internal static RestartResult Resynchronize(ref JpegBitReader reader, int expected, bool corrupt)
    {
        reader.AlignToByte();
        bool damaged = corrupt;
        if (!corrupt && reader.HasDataBeforeMarker())
        {
            damaged = true;
            if (!reader.TryFindRestartMarker(out int number, out _) || number != expected)
            {
                // The expected marker is missing; the data that follows belongs to the next interval.
                return new RestartResult(0, Damaged: true, EndOfData: false);
            }
        }

        while (reader.TryFindRestartMarker(out int number, out int next))
        {
            reader.Restart(next);
            int ahead = (number - expected + MarkerCount) % MarkerCount;
            if (ahead == 0)
            {
                return new RestartResult(0, damaged, EndOfData: false);
            }

            if (ahead <= MostMissingMarkers)
            {
                return new RestartResult(ahead, Damaged: true, EndOfData: false);
            }

            // A stray marker from behind: skip it and look further.
            damaged = true;
        }

        return new RestartResult(0, Damaged: true, EndOfData: true);
    }
}

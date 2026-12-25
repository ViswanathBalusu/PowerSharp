// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Imaging.Metafiles.EmfPlus;

/// <summary>
/// The SerializableObject record of [MS-EMFPLUS] section 2.3.5.2, which carries an image effect (blur, sharpen, a color matrix and so on) for
/// the DrawImagePoints record after it. Effects are not applied: the image is drawn as it is, and one PS1409 says so (FR-IMG-463).
/// </summary>
internal static class EmfPlusEffects
{
    private const int GuidBytes = 16;

    /// <summary>Reads the record and reports the effect.</summary>
    /// <returns><see langword="false"/> when the record is damaged.</returns>
    internal static bool Ignore(MetafileSession session, ref MetafileCursor cursor)
    {
        cursor.Skip(GuidBytes);
        uint size = cursor.U32();
        if (cursor.Failed || size > (uint)cursor.Remaining)
        {
            return false;
        }

        session.Approximated("image effect");
        return true;
    }
}

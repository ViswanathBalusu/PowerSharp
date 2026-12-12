// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Packaging.Zip;

namespace PowerSharp.Packaging.Opc;

/// <content>
/// The verbatim copy of unchanged parts (T06.09.04; FR-PKG-186, FR-PKG-067, FR-ARC-050): a part that nothing changed since the package was
/// opened passes from its source entry into the new archive without being decompressed or compressed again.
/// </content>
/// <remarks>
/// <para>
/// A part is copied when <see cref="PackageWriteOptions.ShouldCopyUnchangedPartsVerbatim"/> holds (<see cref="PackageWriteOptions.CopyUnchangedPartsVerbatim"/>,
/// which is on by default, and not <see cref="PackageWriteOptions.ForceRecompress"/>), the part is still backed by its source entry, and
/// <see cref="OpcPart.IsModified"/> is <see langword="false"/>. The last condition is the one that FR-PKG-187 gives to format writers: it also
/// holds back a part whose relationships, content type or name changed, although the bytes of its content did not (FR-ARC-050 asks for that:
/// verbatim copy is disabled for parts whose relationships changed); such a part is compressed again like one whose content was written, and
/// reading its content takes the decompressing path. An interleaved part (FR-PKG-189) is not one entry but several, so it is always written as
/// one entry that is compressed again.
/// </para>
/// <para>
/// <see cref="DeterministicZipWriter.CopyRawEntry"/> keeps the method, the CRC-32 and both sizes of the source entry, so that the compressed
/// bytes of a copied part are those of the source, whichever encoder wrote them; it adds Zip64 fields only where the new offsets and sizes need
/// them and never needs a data descriptor, so it works in both write modes (FR-PKG-061). The item name is the canonical name of the part, as for
/// a part that is compressed again, not the spelling of the source entry. The compression level, the incompressible-content policy and the
/// entry timestamp of the options do not apply to a copied entry, except that the timestamp in the headers is the one of the options. The
/// CRC-32 of the source entry is verified once before it is trusted (FR-PKG-061), so a source entry with a wrong CRC-32 fails the save with PS0606
/// instead of carrying the wrong value into the new archive. Nothing of the content is read for the content-type signature check (FR-PKG-422).
/// </para>
/// <para>
/// Relationships parts are not copied, whether or not they changed: each is written from the relationships of its part by
/// <see cref="RelationshipsWriter"/> (FR-PKG-160, FR-PKG-161), so that the saved relationships are exactly the model's (a source part that is
/// empty or damaged, or whose types were normalised, is not carried over) and in one canonical form. The test of the round trip of chapter 06
/// (TR-PKG-009) asks for the same relationships, not for the same bytes of them.
/// </para>
/// </remarks>
internal sealed partial class PackageWriter
{
    /// <summary>
    /// Copies an unchanged part from its source entry when the options allow it.
    /// </summary>
    /// <param name="zip">The archive that is written.</param>
    /// <param name="part">The part.</param>
    /// <returns>
    /// <see langword="true"/> when the part was copied; <see langword="false"/> when it must be written from its content, because verbatim
    /// copy is off, the part changed, or its content is not a single entry of the source.
    /// </returns>
    private bool TryCopyVerbatim(DeterministicZipWriter zip, OpcPart part)
    {
        if (!_copyVerbatim || part.IsModified || part.Content is not SourceEntryContent source)
        {
            return false;
        }

        using RawZipEntry raw = _package.OpenRawEntry(source.Entry);
        zip.CopyRawEntry(raw, part.Name.ToZipItemName());
        return true;
    }
}

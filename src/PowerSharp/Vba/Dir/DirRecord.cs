// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Vba.Dir;

/// <summary>
/// One record of the decompressed <c>dir</c> stream: a 16-bit id, a 32-bit size and that many bytes of data ([MS-OVBA] 2.3.4.2).
/// </summary>
/// <remarks>
/// <para>
/// The record is a view: <see cref="Data"/> points into the decompressed buffer of the <see cref="DirStreamReader"/> that produced it
/// and is valid until that reader is disposed. <see cref="ToOwned"/> copies it for records that are kept (the unknown ones of
/// FR-VBA-025).
/// </para>
/// <para>
/// <see cref="PrecededBy"/> is the id of the record that came before this one in the stream, or 0 for the first. A writer that
/// re-emits a preserved record puts it back behind the record it followed.
/// </para>
/// </remarks>
/// <param name="Id">The record id.</param>
/// <param name="Offset">The offset of the record's id in the decompressed stream.</param>
/// <param name="Data">The bytes after the size field; their count is the size field's value.</param>
/// <param name="PrecededBy">The id of the preceding record, or 0 when this is the first.</param>
internal readonly record struct DirRecord(ushort Id, int Offset, ReadOnlyMemory<byte> Data, ushort PrecededBy)
{
    /// <summary>The length of the id and size fields that start every record.</summary>
    internal const int HeaderLength = 6;

    /// <summary>Gets the length of the whole record in the stream: the header and the data.</summary>
    internal int TotalLength => HeaderLength + Data.Length;

    /// <summary>Returns a copy of the record whose data does not depend on the buffer it was read from.</summary>
    /// <returns>The copy.</returns>
    internal DirRecord ToOwned()
    {
        return this with { Data = Data.ToArray() };
    }
}

/// <summary>
/// The ids of the <c>dir</c> stream records that the reader knows ([MS-OVBA] 2.3.4.2).
/// </summary>
/// <remarks>
/// The ids of the Unicode companions (<see cref="DocStringUnicode"/>, <see cref="HelpFile2"/>, <see cref="ConstantsUnicode"/>) are
/// the <c>Reserved</c> fields that the specification places inside the compound records of the project information: the stream is a
/// plain sequence of id, size and data, so they are read as records of their own.
/// </remarks>
internal static class DirRecordIds
{
    /// <summary>PROJECTSYSKIND.</summary>
    internal const ushort SysKind = 0x0001;

    /// <summary>PROJECTLCID.</summary>
    internal const ushort Lcid = 0x0002;

    /// <summary>PROJECTCODEPAGE.</summary>
    internal const ushort CodePage = 0x0003;

    /// <summary>PROJECTNAME.</summary>
    internal const ushort Name = 0x0004;

    /// <summary>PROJECTDOCSTRING.</summary>
    internal const ushort DocString = 0x0005;

    /// <summary>PROJECTHELPFILEPATH, first path.</summary>
    internal const ushort HelpFile1 = 0x0006;

    /// <summary>PROJECTHELPCONTEXT.</summary>
    internal const ushort HelpContext = 0x0007;

    /// <summary>PROJECTLIBFLAGS.</summary>
    internal const ushort LibFlags = 0x0008;

    /// <summary>PROJECTVERSION: the size field is the fixed 4 and is followed by 6 bytes of version.</summary>
    internal const ushort Version = 0x0009;

    /// <summary>PROJECTCONSTANTS.</summary>
    internal const ushort Constants = 0x000C;

    /// <summary>REFERENCEREGISTERED.</summary>
    internal const ushort ReferenceRegistered = 0x000D;

    /// <summary>REFERENCEPROJECT.</summary>
    internal const ushort ReferenceProject = 0x000E;

    /// <summary>PROJECTMODULES.</summary>
    internal const ushort Modules = 0x000F;

    /// <summary>The terminator of the stream.</summary>
    internal const ushort Terminator = 0x0010;

    /// <summary>PROJECTLCIDINVOKE.</summary>
    internal const ushort LcidInvoke = 0x0014;

    /// <summary>REFERENCENAME.</summary>
    internal const ushort ReferenceName = 0x0016;

    /// <summary>REFERENCECONTROL.</summary>
    internal const ushort ReferenceControl = 0x002F;

    /// <summary>The extended half of REFERENCECONTROL: the record that carries <c>LibidExtended</c>, the original type library and the cookie.</summary>
    internal const ushort ReferenceControlExtended = 0x0030;

    /// <summary>REFERENCENAME, Unicode companion (the <c>Reserved</c> field and the name that follow the MBCS name).</summary>
    internal const ushort ReferenceNameUnicode = 0x003E;

    /// <summary>REFERENCEORIGINAL.</summary>
    internal const ushort ReferenceOriginal = 0x0033;

    /// <summary>PROJECTCONSTANTS, Unicode companion.</summary>
    internal const ushort ConstantsUnicode = 0x003C;

    /// <summary>PROJECTHELPFILEPATH, second path.</summary>
    internal const ushort HelpFile2 = 0x003D;

    /// <summary>PROJECTDOCSTRING, Unicode companion.</summary>
    internal const ushort DocStringUnicode = 0x0040;

    /// <summary>PROJECTCOMPATVERSION (optional).</summary>
    internal const ushort CompatVersion = 0x004A;

    /// <summary>
    /// Returns whether an id starts the part of the stream after the project information: the references, the modules and the
    /// terminator. An id that is neither known project information nor one of these is an unknown record (FR-VBA-025).
    /// </summary>
    /// <param name="id">The record id.</param>
    /// <returns><see langword="true"/> when the project information ends before the record.</returns>
    internal static bool StartsLaterSection(ushort id)
    {
        return id is ReferenceName or ReferenceRegistered or ReferenceProject or ReferenceControl or ReferenceOriginal or Modules or Terminator;
    }
}

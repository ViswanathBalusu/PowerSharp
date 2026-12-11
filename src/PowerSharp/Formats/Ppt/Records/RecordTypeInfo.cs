// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Formats.Ppt.Records;

/// <summary>Whether a record type names a container, an atom or either (FR-PPT-011).</summary>
internal enum RecordKind : byte
{
    /// <summary>The record holds data: <c>recVer</c> is below 0xF.</summary>
    Atom = 0,

    /// <summary>The record holds child records: <c>recVer</c> is 0xF.</summary>
    Container = 1,

    /// <summary>
    /// The specification gives the type a container in one structure and an atom in another, or does not settle it; the reader decides from
    /// <see cref="RecordHeader.IsContainer"/>.
    /// </summary>
    Either = 2,
}

/// <summary>The specification that defines a record type (FR-PPT-011).</summary>
internal enum RecordSource : byte
{
    /// <summary>[MS-PPT]: a PowerPoint record, including the host records of OfficeArt (client anchor, client data, client text box).</summary>
    MsPpt = 0,

    /// <summary>[MS-ODRAW]: an Office Drawing record.</summary>
    MsOdraw = 1,
}

/// <summary>
/// One entry of <see cref="RecordTypeTable"/>: what [MS-PPT] and [MS-ODRAW] say about a record type (FR-PPT-011). It is a position in the
/// table; reading a property reads the table, so a lookup and the use of its result allocate nothing.
/// </summary>
/// <param name="Index">The position in the table, 0 to <see cref="RecordTypeTable.Count"/> minus 1.</param>
internal readonly record struct RecordTypeInfo(int Index)
{
    /// <summary>Gets the <c>recType</c> value.</summary>
    internal ushort Type => RecordTypeTable.TypeAt(Index);

    /// <summary>Gets the type as the enumeration of known record types.</summary>
    internal RecordType RecordType => (RecordType)Type;

    /// <summary>Gets the specification's name (<c>RT_Document</c>, <c>OfficeArtDggContainer</c>) without copying it.</summary>
    internal ReadOnlySpan<char> NameSpan => RecordTypeTable.NameAt(Index);

    /// <summary>Gets the specification's name as a string; this allocates, so diagnostic and dump code uses it rather than the reader.</summary>
    /// <returns>The name.</returns>
    internal string GetName()
    {
        return new string(NameSpan);
    }

    /// <summary>Gets whether the type is a container, an atom, or either.</summary>
    internal RecordKind Kind => (RecordKind)RecordTypeTable.KindAt(Index);

    /// <summary>Gets the specification that defines the type.</summary>
    internal RecordSource Source => (RecordSource)RecordTypeTable.SourceAt(Index);

    /// <summary>
    /// Gets the <c>recVer</c> the specification requires, or <see langword="null"/> when it varies or the list does not confirm it. A
    /// container has 15.
    /// </summary>
    internal int? ExpectedVersion
    {
        get
        {
            byte version = RecordTypeTable.ExpectedVersionAt(Index);
            return version == RecordTypeTable.AnyVersion ? null : version;
        }
    }

    /// <summary>
    /// Gets the <c>recInstance</c> the specification requires, or <see langword="null"/> when it varies or the list does not confirm it.
    /// </summary>
    internal int? ExpectedInstance
    {
        get
        {
            ushort instance = RecordTypeTable.ExpectedInstanceAt(Index);
            return instance == RecordTypeTable.AnyInstance ? null : instance;
        }
    }

    /// <summary>
    /// Gets the record types this record may lie in; <see cref="RecordTypeTable.RootParent"/> is the top level of a stream. Empty when the
    /// placement is not checked.
    /// </summary>
    internal ReadOnlySpan<ushort> AllowedParents => RecordTypeTable.ParentsAt(Index);

    /// <summary>Tells whether the record may lie in a parent, or whether its placement is not checked.</summary>
    /// <param name="parentType">The <c>recType</c> of the enclosing container, or <see cref="RecordTypeTable.RootParent"/> at the top level.</param>
    /// <returns><see langword="true"/> when the placement is allowed or unchecked.</returns>
    internal bool IsAllowedIn(ushort parentType)
    {
        ReadOnlySpan<ushort> parents = AllowedParents;
        return parents.IsEmpty || parents.Contains(parentType);
    }
}

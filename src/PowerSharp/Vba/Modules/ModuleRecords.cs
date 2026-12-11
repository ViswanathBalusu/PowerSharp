// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using PowerSharp.Vba.Dir;

namespace PowerSharp.Vba.Modules;

/// <summary>
/// The ids of the <c>dir</c> stream records of the <c>PROJECTMODULES</c> section that <see cref="ModuleReader"/> knows
/// ([MS-OVBA] 2.3.4.2.3). The id of <c>PROJECTMODULES</c> itself and the terminator of the stream are in <see cref="DirRecordIds"/>.
/// </summary>
/// <remarks>
/// The ids of the Unicode companions (<see cref="NameUnicode"/>, <see cref="StreamNameUnicode"/>, <see cref="DocStringUnicode"/>) are
/// the <c>Reserved</c> fields that the specification places inside the compound records of a module: the stream is a plain sequence
/// of id, size and data, so they are read as records of their own, as <see cref="DirRecordIds"/> does for the project information.
/// </remarks>
internal static class ModuleRecordIds
{
    /// <summary>PROJECTCOOKIE.</summary>
    internal const ushort ProjectCookie = 0x0013;

    /// <summary>MODULENAME: the first record of a module.</summary>
    internal const ushort Name = 0x0019;

    /// <summary>MODULENAMEUNICODE.</summary>
    internal const ushort NameUnicode = 0x0047;

    /// <summary>MODULESTREAMNAME.</summary>
    internal const ushort StreamName = 0x001A;

    /// <summary>MODULESTREAMNAME, Unicode companion.</summary>
    internal const ushort StreamNameUnicode = 0x0032;

    /// <summary>MODULEDOCSTRING.</summary>
    internal const ushort DocString = 0x001C;

    /// <summary>MODULEDOCSTRING, Unicode companion.</summary>
    internal const ushort DocStringUnicode = 0x0048;

    /// <summary>MODULEOFFSET: the length of the <c>PerformanceCache</c> that precedes the compressed source.</summary>
    internal const ushort Offset = 0x0031;

    /// <summary>MODULEHELPCONTEXT.</summary>
    internal const ushort HelpContext = 0x001E;

    /// <summary>MODULECOOKIE.</summary>
    internal const ushort Cookie = 0x002C;

    /// <summary>MODULEREADONLY.</summary>
    internal const ushort ReadOnly = 0x0025;

    /// <summary>MODULEPRIVATE.</summary>
    internal const ushort Private = 0x0028;

    /// <summary>The terminator of one module.</summary>
    internal const ushort Terminator = 0x002B;
}

/// <summary>
/// The records of one module in the <c>dir</c> stream, decoded with the project code page (FR-VBA-023). A member is
/// <see langword="null"/> when its record was absent.
/// </summary>
/// <remarks>
/// A record that appears twice, or whose size its id does not allow, is kept in <see cref="UnknownRecords"/> and the first well-formed
/// one wins, as in <see cref="DirProjectInformation"/> (FR-VBA-025).
/// </remarks>
internal sealed class DirModuleRecord
{
    /// <summary>Gets the offset of the module's first record in the decompressed <c>dir</c> stream.</summary>
    internal int Offset { get; init; }

    /// <summary>Gets the MBCS <c>MODULENAME</c>.</summary>
    internal string? Name { get; set; }

    /// <summary>Gets the <c>MODULENAMEUNICODE</c>.</summary>
    internal string? NameUnicode { get; set; }

    /// <summary>Gets the MBCS <c>MODULESTREAMNAME</c>.</summary>
    internal string? StreamName { get; set; }

    /// <summary>Gets the Unicode companion of <c>MODULESTREAMNAME</c>.</summary>
    internal string? StreamNameUnicode { get; set; }

    /// <summary>Gets the MBCS <c>MODULEDOCSTRING</c>.</summary>
    internal string? DocString { get; set; }

    /// <summary>Gets the Unicode companion of <c>MODULEDOCSTRING</c>.</summary>
    internal string? DocStringUnicode { get; set; }

    /// <summary>Gets <c>MODULEOFFSET</c> (<c>TextOffset</c>): where the compressed source starts in the module stream.</summary>
    internal uint? TextOffset { get; set; }

    /// <summary>Gets <c>MODULEHELPCONTEXT</c>.</summary>
    internal int? HelpContext { get; set; }

    /// <summary>Gets <c>MODULECOOKIE</c>.</summary>
    internal ushort? Cookie { get; set; }

    /// <summary>Gets the id of the <c>MODULETYPE</c> record: 0x21 for a procedural module, 0x22 for a document, class or designer module.</summary>
    internal ushort? ModuleType { get; set; }

    /// <summary>Gets a value indicating whether the module has a <c>MODULEREADONLY</c> record.</summary>
    internal bool IsReadOnly { get; set; }

    /// <summary>Gets a value indicating whether the module has a <c>MODULEPRIVATE</c> record.</summary>
    internal bool IsPrivate { get; set; }

    /// <summary>Gets the records of the module that were not recognised, copied from the stream, in stream order.</summary>
    internal List<DirRecord> UnknownRecords { get; } = [];
}

/// <summary>
/// The <c>PROJECTMODULES</c> section of the <c>dir</c> stream: its count and cookie and the records of every module (FR-VBA-023).
/// </summary>
internal sealed class DirModulesSection
{
    /// <summary>Gets the module count that <c>PROJECTMODULES</c> declares, or <see langword="null"/> when the record is absent. The reader does not trust it: it reads the modules that are there.</summary>
    internal int? DeclaredCount { get; set; }

    /// <summary>Gets <c>PROJECTCOOKIE</c>.</summary>
    internal ushort? ProjectCookie { get; set; }

    /// <summary>Gets the modules, in stream order.</summary>
    internal List<DirModuleRecord> Modules { get; } = [];

    /// <summary>Gets the records of the section that belong to no module and are not recognised, copied from the stream.</summary>
    internal List<DirRecord> UnknownRecords { get; } = [];
}

/// <summary>A module that <see cref="ModuleReader"/> built, with the <c>dir</c> records it came from.</summary>
/// <param name="Module">The module, not yet attached to a project.</param>
/// <param name="Record">The module's records of the <c>dir</c> stream, which a writer needs for what the model does not hold (the documentation strings, the help context, the read-only flag and the unknown records).</param>
/// <param name="StreamName">The name of the module stream that held the source, or <see langword="null"/> when the project has no such stream and the module is empty.</param>
internal sealed record ModuleReadResult(VbaModule Module, DirModuleRecord Record, string? StreamName);

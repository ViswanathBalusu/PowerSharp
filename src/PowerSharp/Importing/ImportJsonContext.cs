// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json.Serialization;

namespace PowerSharp.Formats;

/// <summary>
/// The source-generated JSON contract of the import report (spec 31 FR-IMP-006): it reads and writes <see cref="ImportReport"/>,
/// <see cref="ImportedUnitReport"/> and <see cref="FontSubstitution"/> without reflection, so it is safe for NativeAOT and trimming.
/// </summary>
/// <remarks>
/// <para>
/// Property names are camelCase and appear in the declaration order of the records; a property that is <see langword="null"/> is written as JSON
/// <c>null</c>, so every object has all its keys; <see cref="ImportSourceKind"/> is its lower-case token; an element ref is its canonical string; the diagnostic counts are
/// ordered by code. The output has no insignificant white space, and the same report always gives the same text. A missing property is
/// an error when the report is read.
/// </para>
/// <para>
/// The context is internal, like the other contracts of the library; <see cref="ImportReport.ToJson"/> and <see cref="ImportReport.FromJson(string)"/>
/// are its public door. Its type information (<c>ImportJsonContext.Default.ImportReport</c>) goes to a schema generator unchanged.
/// </para>
/// </remarks>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    RespectNullableAnnotations = true,
    RespectRequiredConstructorParameters = true)]
[JsonSerializable(typeof(ImportReport))]
[JsonSerializable(typeof(ImportedUnitReport))]
[JsonSerializable(typeof(FontSubstitution))]
internal sealed partial class ImportJsonContext : JsonSerializerContext
{
}

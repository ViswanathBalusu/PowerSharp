// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json.Serialization;

namespace PowerSharp.Import.Pdf;

/// <summary>The source-generated JSON contract of <see cref="PdfSourceInfo"/> (spec 31 FR-IMP-478), safe for NativeAOT and trimming. Every property is written, also a <see langword="null"/> one.</summary>
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(PdfSourceInfo))]
internal sealed partial class PdfJsonContext : JsonSerializerContext;

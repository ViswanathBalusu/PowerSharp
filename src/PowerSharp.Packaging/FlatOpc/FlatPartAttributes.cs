// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Packaging.FlatOpc;

/// <summary>
/// The optional attributes of a <c>pkg:part</c> element that have no counterpart in the package model (FR-PKG-385): the flat OPC writer writes
/// them back only for the parts that had them in the document that was read.
/// </summary>
/// <param name="Compression">The value of <c>pkg:compression</c>, as it was written (for example <c>normal</c> or <c>store</c>), or <see langword="null"/> when the part had none.</param>
/// <param name="Padding">The value of <c>pkg:padding</c>, as it was written, or <see langword="null"/> when the part had none.</param>
internal sealed record FlatPartAttributes(string? Compression, string? Padding);

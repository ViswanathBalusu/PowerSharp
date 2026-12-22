// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Tests.Formats.Pptx.Charts;

/// <summary>Names a row of a mapping table of spec 16 that a test covers.</summary>
/// <param name="table">The number of the table, such as <c>5.3.1</c>.</param>
/// <param name="row">The element or attribute, as the first column of the table names it.</param>
[AttributeUsage(AttributeTargets.Method | AttributeTargets.Class, AllowMultiple = true)]
internal sealed class MappingRowAttribute(string table, string row) : Attribute
{
    /// <summary>Gets the number of the table.</summary>
    public string Table { get; } = table;

    /// <summary>Gets the element or attribute.</summary>
    public string Row { get; } = row;
}

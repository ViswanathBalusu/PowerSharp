// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Packaging.Opc;

/// <summary>The conformance class of an Office Open XML package (ECMA-376 Part 1, clause 2; spec 06 section 3.3).</summary>
public enum ConformanceClass
{
    /// <summary>Transitional: the vocabulary of the Transitional namespaces, which Office reads and writes by default.</summary>
    Transitional = 0,

    /// <summary>Strict: the vocabulary of the Strict namespaces (<c>http://purl.oclc.org/ooxml/…</c>).</summary>
    Strict = 1,
}

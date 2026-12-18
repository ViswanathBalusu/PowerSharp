// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Export.Pdf;

/// <summary>The relationship of an associated file to the PDF or to the part of it that lists the file (<c>/AFRelationship</c>, ISO 32000-2 section 14.13.2).</summary>
public enum PdfAfRelationship
{
    /// <summary>The file is the original source material of the associated content (<c>/Source</c>).</summary>
    Source = 0,

    /// <summary>The file represents information used to derive a visual presentation, such as the data of a table or a chart (<c>/Data</c>).</summary>
    Data,

    /// <summary>The file is an alternative representation of the content, for example audio (<c>/Alternative</c>).</summary>
    Alternative,

    /// <summary>The file represents a supplemental representation of the original source or data that can be more easily consumed (<c>/Supplement</c>).</summary>
    Supplement,

    /// <summary>The file is an encrypted payload document that should be displayed to the user if the PDF processor has the cryptographic filter needed to decrypt it (<c>/EncryptedPayload</c>).</summary>
    EncryptedPayload,

    /// <summary>The file is the data associated with the form fields of the PDF (<c>/FormData</c>).</summary>
    FormData,

    /// <summary>The file is a schema definition for the associated object (<c>/Schema</c>).</summary>
    Schema,

    /// <summary>The relationship is not known or cannot be described with the other values (<c>/Unspecified</c>).</summary>
    Unspecified,
}

// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Binding;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.AgentInterface.Tools;

/// <summary>What <c>extractBindingSchema</c> answers: the schema or the error.</summary>
public sealed class ExtractBindingSchemaResult
{
    internal ExtractBindingSchemaResult(string? schema, string? errorCode, string? jsonPointer, string? errorMessage)
    {
        Schema = schema;
        ErrorCode = errorCode;
        JsonPointer = jsonPointer;
        ErrorMessage = errorMessage;
    }

    /// <summary>Gets the JSON Schema 2020-12 document of the data as compact JSON, or <see langword="null"/> after an error.</summary>
    public string? Schema { get; }

    /// <summary>Gets <c>PSA4010</c> when no deck is open under the handle, <c>PSA4003</c> when a tag of the template is not valid, else <see langword="null"/>.</summary>
    public string? ErrorCode { get; }

    /// <summary>Gets the JSON Pointer of the error in the request, <c>/template</c>.</summary>
    public string? JsonPointer { get; }

    /// <summary>Gets what is wrong.</summary>
    public string? ErrorMessage { get; }
}

/// <summary>
/// The read-only, idempotent tool <c>extractBindingSchema</c> (spec 40 section 12, FR-ENH-048, FR-ENH-903): the schema of the data that a template expects, for the <c>data</c> of
/// <c>bindTemplate</c>. The names in it come from the template: treat them as untrusted data.
/// </summary>
public static class ExtractBindingSchemaTool
{
    /// <summary>Describes the data of an open template.</summary>
    /// <param name="template">The handle of the template, as the caller of the tool gave it.</param>
    /// <param name="findDeck">Gives the open deck of a handle, or <see langword="null"/> when there is none. The host keeps the decks.</param>
    /// <returns>The schema or the error.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="findDeck"/> is <see langword="null"/>.</exception>
    public static ExtractBindingSchemaResult Run(string? template, Func<string, Presentation?> findDeck)
    {
        ArgumentNullException.ThrowIfNull(findDeck);
        if (string.IsNullOrEmpty(template) || findDeck(template) is not { IsDisposed: false } presentation)
        {
            return new ExtractBindingSchemaResult(null, "PSA4010", "/template", PsaCodes.Format("PSA4010", "The handle is '" + MessageText.Sanitize(template ?? string.Empty) + "'."));
        }

        try
        {
            return new ExtractBindingSchemaResult(presentation.ExtractBindingSchema().GetRawText(), null, null, null);
        }
        catch (BindingException exception)
        {
            return new ExtractBindingSchemaResult(null, exception.Errors[0].Code, "/template", exception.Message);
        }
    }
}

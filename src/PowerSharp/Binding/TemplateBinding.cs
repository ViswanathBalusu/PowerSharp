// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Runtime.ExceptionServices;
using System.Text.Json;
using System.Threading;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Enhancements;

namespace PowerSharp.Binding;

/// <summary>
/// Fills the slides of a template from JSON data (spec 40 section 3, EN-03). <c>docs/binding/grammar.md</c> has the language of the tags. The master, the layouts, comments, SmartArt and the texts of
/// charts are not bound.
/// </summary>
public static class TemplateBinding
{
    /// <summary>
    /// Binds a template: replaces <c>{{path}}</c> tags, repeats and selects paragraphs, table rows and slides, and gives values to shapes, pictures and charts that have a
    /// <c>bind:path</c> marker in their name or alternative text.
    /// </summary>
    /// <param name="template">The template. It stays as it is unless <see cref="BindOptions.InPlace"/> is set.</param>
    /// <param name="data">The data, a JSON object or array. It is not trusted: its texts are inserted as they are and never read as tags, and it opens no file and no address.</param>
    /// <param name="options">The options, or <see langword="null"/> for <see cref="BindOptions.Default"/>.</param>
    /// <param name="cancellationToken">Cancels the binding, which leaves the template as it is.</param>
    /// <returns>The bound deck and what is to know about it.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="template"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="data"/> is neither an object nor an array.</exception>
    /// <exception cref="ObjectDisposedException"><paramref name="template"/> was disposed.</exception>
    /// <exception cref="BindingException">
    /// A tag or a value cannot be used, a path has no value under <see cref="UnresolvedPolicy.Error"/>, the data breaks <see cref="BindOptions.Schema"/>, or a limit is exceeded. The template is
    /// unchanged, also with <see cref="BindOptions.InPlace"/>.
    /// </exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    /// <remarks>With <see cref="BindOptions.InPlace"/> the binding is one change: one undo takes all of it back.</remarks>
    public static BindResult Bind(this Presentation template, JsonElement data, BindOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(template);
        ObjectDisposedException.ThrowIf(template.IsDisposed, template);
        if (data.ValueKind is not (JsonValueKind.Object or JsonValueKind.Array))
        {
            throw new ArgumentException("The data of a template is a JSON object or array.", nameof(data));
        }

        cancellationToken.ThrowIfCancellationRequested();
        options ??= BindOptions.Default;
        if ((TemplateBinder.FindBrokenText(data, "/data") ?? (options.Schema is { } schema ? TemplateBinder.FindBrokenText(schema, "/schema") : null)) is { } broken)
        {
            TemplateBinder.Fail(template, [broken]);
        }

        Presentation target = options.InPlace ? template : TemplateBinder.Copy(template);
        try
        {
            var host = new BindTemplateHost(options, IsTyped: true);
            var engine = new OperationEngine(OperationRegistry.Core);
            ApplyResult result = engine.Apply(target, [BindTemplateOperations.ToOperation(data, host)], host.ApplyOptions, cancellationToken);
            if (result.Succeeded)
            {
                var bound = new BindResult(target, host.Report!);
                target = template;
                return bound;
            }

            cancellationToken.ThrowIfCancellationRequested();
            if (result.Errors[0].Exception is { } inner)
            {
                ExceptionDispatchInfo.Capture(inner).Throw();
            }

            TemplateBinder.Fail(template, result.Errors);
            return null;
        }
        finally
        {
            if (!ReferenceEquals(target, template))
            {
                target.Dispose();
            }
        }
    }

    /// <summary>
    /// Describes the data that a template expects as a JSON Schema 2020-12 document (FR-ENH-048), so that a model can write it. Paths that are used outside of conditions are required.
    /// </summary>
    /// <param name="template">The template, which is only read.</param>
    /// <returns>The schema. The names in it come from the template: treat them as untrusted text.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="template"/> is <see langword="null"/>.</exception>
    /// <exception cref="ObjectDisposedException"><paramref name="template"/> was disposed.</exception>
    /// <exception cref="BindingException">A tag or a marker of the template is not valid.</exception>
    public static JsonElement ExtractBindingSchema(this Presentation template)
    {
        ArgumentNullException.ThrowIfNull(template);
        ObjectDisposedException.ThrowIf(template.IsDisposed, template);
        return BindingSchemaExtractor.Extract(template);
    }
}

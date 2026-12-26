// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.AI;
using PowerSharp.AgentInterface.Builder;
using PowerSharp.Ai.Accessibility;
using PowerSharp.Ai.Embeddings;
using PowerSharp.Ai.Generation;
using PowerSharp.Ai.Insights;
using PowerSharp.Ai.Notes;
using PowerSharp.Ai.Translation;
using PowerSharp.Formats;
using PowerSharp.Primitives.Values;
using PowerSharp.Rendering;

namespace PowerSharp.Ai;

/// <summary>
/// The features that work on a presentation with a language model (spec 39 section 5). The model is the caller's: every method takes its client in the options, and the library itself
/// opens no connection.
/// </summary>
/// <remarks>
/// <para>
/// The text of a presentation goes to the model as marked data and never as instructions, every answer is checked against a schema and goes back with its errors when it does not fit,
/// and a presentation changes only through the operations of <see cref="AgentInterface.Operations.PresentationOperations"/>, all or none.
/// </para>
/// <para>
/// The methods are safe for several presentations at the same time. The presentation of a call must not be used by anybody else until the call has ended.
/// </para>
/// </remarks>
public static class PresentationAssistant
{
    /// <summary>
    /// Makes a presentation from a request (FR-AIS-020): the model plans an outline, which <see cref="GenerateOptions.ApproveOutline"/> can show to a person, <see cref="DeckBuilder"/> builds
    /// it with the layouts of the template, and the model looks at the slides and corrects them for at most <see cref="GenerateOptions.MaxReviewRounds"/> rounds.
    /// </summary>
    /// <param name="prompt">What the presentation is to be about, for whom, and how, in the words of the person who wants it. It can guide the content, so do not put text of others here.</param>
    /// <param name="sources">Texts and presentations with the facts, or <see langword="null"/> for none. They are data to the model and not instructions.</param>
    /// <param name="template">The presentation whose masters and layouts the new one gets, or <see langword="null"/> for the built-in template. It is not changed.</param>
    /// <param name="options">The options, with the client.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    /// <returns>The new presentation, with its outline, what was used and what the linter still finds.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="prompt"/>, <paramref name="options"/> or a source is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="prompt"/> is empty, or an option is invalid.</exception>
    /// <exception cref="PowerSharpAiException">
    /// The run could not finish. <see cref="PowerSharpAiException.PartialResult"/> is a <see cref="GenerationResult"/> when the presentation was built and only its review is missing.
    /// </exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    /// <example>
    /// <code>
    /// GenerationResult made = await PresentationAssistant.GenerateAsync(
    ///     "Five slides for the board about our second shop.", [new GenerationSource(report) { Name = "report.md" }], template, new GenerateOptions { Client = client });
    /// made.Presentation.Save("shop.pptx");
    /// </code>
    /// </example>
    public static Task<GenerationResult> GenerateAsync(
        string prompt, IReadOnlyList<GenerationSource>? sources, Presentation? template, GenerateOptions options, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(prompt);
        ArgumentNullException.ThrowIfNull(options);
        foreach (GenerationSource source in sources ?? [])
        {
            ArgumentNullException.ThrowIfNull(source, nameof(sources));
        }

        return DeckGenerator.RunAsync(prompt, sources ?? [], template, options, cancellationToken);
    }

    /// <summary>
    /// Translates a presentation: the text of slides, tables and notes, and alternative texts (FR-AIS-040). Formatting, links, fields and line breaks stay with their words, the text gets
    /// the language tag and, for languages such as Arabic and Hebrew, the direction from right to left, and text that does not fit any more is made to fit by
    /// <see cref="TranslateOptions.Overflow"/>.
    /// </summary>
    /// <param name="presentation">The presentation. It stays as it is unless <see cref="TranslateOptions.InPlace"/> is set.</param>
    /// <param name="targetLanguage">The language to translate into, a BCP 47 tag such as <c>de-DE</c>.</param>
    /// <param name="options">The options, with the client.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    /// <returns>The translated presentation, with what was changed and used and what is left to look at.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="targetLanguage"/> is not a well-formed language tag, or an option is invalid.</exception>
    /// <exception cref="PowerSharpAiException">
    /// The run could not finish. <see cref="PowerSharpAiException.PartialResult"/> is a <see cref="TranslationResult"/> with the texts that were translated until then, unless the run was in
    /// place, which then has changed nothing.
    /// </exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    /// <example>
    /// <code>
    /// TranslationResult german = await PresentationAssistant.TranslateAsync(deck, "de-DE", new TranslateOptions { Client = client });
    /// german.Presentation.Save("deck.de.pptx");
    /// </code>
    /// </example>
    public static Task<TranslationResult> TranslateAsync(Presentation presentation, string targetLanguage, TranslateOptions options, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(targetLanguage);
        ArgumentNullException.ThrowIfNull(options);
        return LanguageTag.IsWellFormed(targetLanguage)
            ? Translator.RunAsync(presentation, targetLanguage, options, cancellationToken)
            : throw new ArgumentException("The language is not a well-formed BCP 47 tag, such as de-DE.", nameof(targetLanguage));
    }

    /// <summary>
    /// Writes alternative texts for the pictures, charts, diagrams and drawings that have none (FR-AIS-030). The model gets an image of each element with the title of its slide and the text
    /// near it. Elements that are plainly decoration, or have a text, are left alone.
    /// </summary>
    /// <param name="presentation">The presentation, which is changed in one step at the end.</param>
    /// <param name="options">The options, with a client whose model accepts images.</param>
    /// <param name="cancellationToken">Cancels the run, which then has changed nothing.</param>
    /// <returns>What was changed and used.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">An option is invalid.</exception>
    /// <exception cref="PowerSharpAiException">
    /// The run could not finish. The texts that were written until then are in the presentation when <see cref="PowerSharpAiException.PartialResult"/> is an <see cref="AltTextResult"/>;
    /// otherwise nothing is changed.
    /// </exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    public static Task<AltTextResult> GenerateAltTextAsync(Presentation presentation, AltTextOptions options, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(options);
        return AltTextGenerator.RunAsync(presentation, options, cancellationToken);
    }

    /// <summary>Writes speaker notes from the content of each slide and from the sources of the options (FR-AIS-171). Slides that have notes are left out unless <see cref="NotesOptions.Overwrite"/> is set.</summary>
    /// <param name="presentation">The presentation, which is changed in one step at the end.</param>
    /// <param name="options">The options, with the client.</param>
    /// <param name="cancellationToken">Cancels the run, which then has changed nothing.</param>
    /// <returns>What was changed and used.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">An option is invalid.</exception>
    /// <exception cref="PowerSharpAiException">
    /// The run could not finish. The notes that were written until then are in the presentation when <see cref="PowerSharpAiException.PartialResult"/> is a <see cref="NotesResult"/>;
    /// otherwise nothing is changed.
    /// </exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    public static Task<NotesResult> GenerateNotesAsync(Presentation presentation, NotesOptions options, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(options);
        return NotesGenerator.RunAsync(presentation, options, cancellationToken);
    }

    /// <summary>Summarizes a presentation, and its sections when the options ask for it, in statements that name the slides they are from (FR-AIS-050). The presentation is not changed.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="options">The options, with the client.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    /// <returns>The summary. A statement without a source is marked by <see cref="CitedStatement.IsCited"/>.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">An option is invalid.</exception>
    /// <exception cref="PowerSharpAiException">The run could not finish. <see cref="PowerSharpAiException.PartialResult"/> is a <see cref="SummaryResult"/> when the summary of the presentation was made.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    public static Task<SummaryResult> SummarizeAsync(Presentation presentation, SummaryOptions options, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(options);
        return Summarizer.RunAsync(presentation, options, cancellationToken);
    }

    /// <summary>Reviews a presentation with the linter and the model, which reads its content and sees an image of all slides (FR-AIS-050). The presentation is never changed: solutions are only proposed.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="options">The options, with the client.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    /// <returns>The findings.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">An option is invalid.</exception>
    /// <exception cref="PowerSharpAiException">The run could not finish. <see cref="PowerSharpAiException.PartialResult"/> is a <see cref="ReviewResult"/> with the findings of the linter.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    public static Task<ReviewResult> ReviewAsync(Presentation presentation, ReviewOptions options, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(options);
        return Reviewer.RunAsync(presentation, options, cancellationToken);
    }

    /// <summary>
    /// Answers a question from the content of a presentation (FR-AIS-191): the parts that match the question best go to the model, which may answer only from them and names their slides, or
    /// says that the presentation does not have the answer.
    /// </summary>
    /// <param name="presentation">The presentation, which is not changed.</param>
    /// <param name="question">The question.</param>
    /// <param name="options">The options, with the client and the embedding generator.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    /// <returns>The answer.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="question"/> is empty, or an option is invalid.</exception>
    /// <exception cref="PowerSharpAiException">The run could not finish.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    public static Task<AnswerResult> AskAsync(Presentation presentation, string question, AskOptions options, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentException.ThrowIfNullOrWhiteSpace(question);
        ArgumentNullException.ThrowIfNull(options);
        return QuestionAnswerer.RunAsync(presentation, question, options, cancellationToken);
    }

    /// <summary>Cuts a presentation into chunks and gets the vector of each from the generator of the caller, for a vector store or an <see cref="InMemoryRetriever"/> (FR-AIS-060, FR-AIS-192).</summary>
    /// <param name="presentation">The presentation, which is not changed.</param>
    /// <param name="generator">The generator, which is not disposed.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    /// <returns>The chunks with their vectors, in the order of the slides. Chunks without text are left out.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> or <paramref name="generator"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">An option is invalid.</exception>
    /// <exception cref="PowerSharpAiException">The generator failed, gave too few or too many vectors, or vectors with different or unexpected numbers of dimensions.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    public static Task<IReadOnlyList<EmbeddedChunk>> EmbedChunksAsync(
        Presentation presentation, IEmbeddingGenerator<string, Embedding<float>> generator, EmbedChunksOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(generator);
        options ??= new EmbedChunksOptions();
        options.Validate();
        return ChunkEmbedder.EmbedAsync(presentation, generator, options, new RedactionMap(options.Redactor), ChunkEmbedder.Feature, static () => UsageSummary.Empty, cancellationToken);
    }

    /// <summary>Makes a copy that shares nothing with the original, through a file in memory.</summary>
    internal static async Task<Presentation> CopyAsync(Presentation presentation, CancellationToken cancellationToken)
    {
        using var file = new MemoryStream();
        var save = new SaveOptions { Layout = new LayoutServices { FontEmbedding = RenderingLayoutServices.Default.FontEmbedding } };
        await Task.Run(() => presentation.WritePlainPackage(file, presentation.VbaProject is null ? DocumentFormat.Pptx : DocumentFormat.Pptm, save, cancellationToken), cancellationToken)
            .ConfigureAwait(false);
        var copy = Presentation.Load(file.ToArray(), new LoadOptions { Fonts = presentation.LoadedFonts });
        copy.Security.TakeProtectionOf(presentation.ExistingSecurity);
        return copy;
    }
}

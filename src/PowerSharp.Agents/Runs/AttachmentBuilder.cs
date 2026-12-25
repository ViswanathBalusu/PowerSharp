// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.AI;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Ai;
using PowerSharp.Imaging;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Agents;

/// <summary>
/// Turns the files that a person sent with a message into content for the model (FR-AGT-165): a picture into an image within the vision budget, a text into delimited data within a
/// token budget. A presentation gives no content: the model reads it through tools (<see cref="AttachedDecks"/>). Nothing of a file goes into the instructions.
/// </summary>
internal sealed class AttachmentBuilder(AgentHostOptions options)
{
    // No common text has more bytes for each token than this, so that not more of a large file is read than can be used.
    private const int MaxBytesPerToken = 16;

    /// <summary>Reads the files.</summary>
    /// <param name="run">The run, whose principal owns the files.</param>
    /// <param name="message">The message that names the files.</param>
    /// <param name="uploads">The uploads of the workspace.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    /// <returns>For each file its name and facts as data, and then its content. A file that was deleted is left out.</returns>
    internal async ValueTask<IReadOnlyList<AIContent>> BuildAsync(
        RunContext run, UserMessage message, IReadOnlyList<StoredFile> uploads, CancellationToken cancellationToken)
    {
        var contents = new List<AIContent>();
        long tokens = options.Context.AttachmentBudget;
        int images = options.Context.MaxAttachedImages;
        foreach (string id in message.Uploads.Distinct(StringComparer.Ordinal))
        {
            if (uploads.FirstOrDefault(file => file.Id == id) is not { } file || UploadRecord.TypeOf(file.MediaType) is var type && type == UploadType.Deck)
            {
                continue;
            }

            var facts = new JsonObject { ["attachment"] = file.Id, ["name"] = file.Name, ["mediaType"] = file.MediaType, ["size"] = file.Size };
            if (type == UploadType.Image ? images == 0 : tokens <= 0)
            {
                Add(facts, "leftOut", "There were more files than fit into one request.");
                continue;
            }

            Stream? content = await StoreCall.RunAsync(
                () => options.ArtifactStore.OpenAsync(run.Principal, run.WorkspaceId, file.Id, cancellationToken), cancellationToken).ConfigureAwait(false);
            if (content is null)
            {
                continue;
            }

            await using (content.ConfigureAwait(false))
            {
                if (type == UploadType.Image)
                {
                    images--;
                    await AddImageAsync(facts, file, content).ConfigureAwait(false);
                }
                else
                {
                    tokens -= await AddTextAsync(facts, content, tokens).ConfigureAwait(false);
                }
            }
        }

        return contents;

        void Add(JsonObject facts, string? name = null, string? value = null)
        {
            if (name is not null)
            {
                facts[name] = value;
            }

            contents.Add(new TextContent(PromptData.OfJson(ToolJson.Write(facts))));
        }

        async ValueTask AddImageAsync(JsonObject facts, StoredFile file, Stream content)
        {
            byte[] data = new byte[file.Size];
            await content.ReadExactlyAsync(data, cancellationToken).ConfigureAwait(false);
            DataContent? image;
            try
            {
                image = AttachedImage.Render(data, file.MediaType, options.Session, cancellationToken);
            }
            catch (PowerSharpException)
            {
                // The head of a picture can be right and the rest broken. The reason can quote the file, so it stays here.
                image = null;
            }

            if (image is null)
            {
                Add(facts, "leftOut", "The picture cannot be read.");
                return;
            }

            Add(facts);
            contents.Add(image);
        }

        async ValueTask<long> AddTextAsync(JsonObject facts, Stream content, long budget)
        {
            (string text, bool isCut) = await ReadAsync(content, budget * MaxBytesPerToken, cancellationToken).ConfigureAwait(false);
            // The end must not hide a value from the redactor.
            string shown = Fit(text, budget);
            shown = shown.Length < text.Length ? Cut(text, RedactionBinding.Cut(options.Redactor, text, shown.Length)) : shown;
            if (isCut || shown.Length < text.Length)
            {
                facts["truncated"] = true;
                facts["shownCharacters"] = shown.Length;
            }

            Add(facts);
            contents.Add(new TextContent(PromptData.OfText(shown)));
            return options.Tools.Tokens.Count(shown);
        }
    }

    private static async ValueTask<(string Text, bool IsCut)> ReadAsync(Stream content, long maxCharacters, CancellationToken cancellationToken)
    {
        using var reader = new StreamReader(content, Encoding.UTF8, detectEncodingFromByteOrderMarks: true, leaveOpen: true);
        var text = new StringBuilder();
        char[] buffer = new char[8 * 1024];
        while (text.Length <= maxCharacters)
        {
            int count = await reader.ReadBlockAsync(buffer, cancellationToken).ConfigureAwait(false);
            if (count == 0)
            {
                return (text.ToString(), false);
            }

            _ = text.Append(buffer, 0, count);
        }

        return (Cut(text.ToString(), (int)maxCharacters), true);
    }

    // The longest beginning of the text that the budget allows.
    private string Fit(string text, long budget)
    {
        ITokenEstimator tokens = options.Tools.Tokens;
        if (tokens.Count(text) <= budget)
        {
            return text;
        }

        int low = 0;
        int high = text.Length;
        while (low + 1 < high)
        {
            int middle = low + ((high - low) / 2);
            if (tokens.Count(Cut(text, middle)) <= budget)
            {
                low = middle;
            }
            else
            {
                high = middle;
            }
        }

        return Cut(text, low);
    }

    // Never between the two halves of a character.
    private static string Cut(string text, int length)
    {
        return text[..(length > 0 && length < text.Length && char.IsHighSurrogate(text[length - 1]) ? length - 1 : length)];
    }
}

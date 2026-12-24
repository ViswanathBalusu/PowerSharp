// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace PowerSharp.Agents.A2A;

/// <summary>
/// Makes the input of the agent of the parts of a message (FR-AGT-259): texts are what the person says, and files become uploads of the workspace, where the host looks at what they
/// really are. A URL is never fetched here. What the client says about a file counts for nothing but its name.
/// </summary>
internal sealed class PartReader(AgentHost host, IA2AUrlPartResolver? resolver)
{
    /// <summary>Refuses what a new task cannot begin with, before anything is made for it.</summary>
    internal void RequireInput(IReadOnlyList<InputPart> parts)
    {
        foreach (InputPart part in parts)
        {
            if (part.Kind == PartKind.Data)
            {
                throw IsResponse(part) || A2uiParts.IsA2ui(part)
                    ? A2AError.InvalidParams.Because("An answer to a question names the task that asked it.", "message.taskId")
                    : UnknownData(part);
            }

            if (part.Kind == PartKind.Url && (resolver is null || !Uri.TryCreate(part.Value.GetString(), UriKind.Absolute, out _)))
            {
                throw RefusedUrl(part);
            }
        }

        if (parts.All(static part => part.Kind == PartKind.Text && string.IsNullOrWhiteSpace(part.Value.GetString())))
        {
            throw A2AError.InvalidParams.Because("The message is empty.", "message.parts");
        }
    }

    /// <summary>Uploads the files. When one of them is refused, those before it are deleted again.</summary>
    internal async ValueTask<IReadOnlyList<UserInput>> ReadAsync(Principal principal, string workspaceId, IReadOnlyList<InputPart> parts, CancellationToken cancellationToken)
    {
        var input = new List<UserInput>();
        try
        {
            foreach (InputPart part in parts)
            {
                input.Add(part.Kind == PartKind.Text ? new TextInput(part.Value.GetString()!) : await UploadAsync(principal, workspaceId, part, cancellationToken).ConfigureAwait(false));
            }

            return input;
        }
        catch
        {
            await DeleteAsync(principal, workspaceId, input).ConfigureAwait(false);
            throw;
        }
    }

    /// <summary>Deletes the files of a message that did not get to the agent.</summary>
    internal async ValueTask DeleteAsync(Principal principal, string workspaceId, IReadOnlyList<UserInput> input)
    {
        foreach (UploadInput upload in input.OfType<UploadInput>())
        {
            try
            {
                await host.Artifacts.DeleteUploadAsync(principal, workspaceId, upload.UploadId, CancellationToken.None).ConfigureAwait(false);
            }
            catch (AgentHostException)
            {
                // What went wrong first is what the client has to know. The person sees the file and can delete it.
            }
        }
    }

    /// <summary>Gets the answers to questions of a message, or an empty list for one that has only text.</summary>
    /// <param name="parts">The parts of the message.</param>
    /// <param name="questions">The open questions of the task, for the actions of A2UI.</param>
    internal static IReadOnlyList<InteractionResponse> ReadResponses(IReadOnlyList<InputPart> parts, IReadOnlyList<Interaction> questions)
    {
        var responses = new List<InteractionResponse>();
        foreach (InputPart part in parts.Where(static part => part.Kind != PartKind.Text))
        {
            if (A2uiParts.IsA2ui(part))
            {
                responses.AddRange(A2uiParts.Read(part, questions));
                continue;
            }

            responses.Add(IsResponse(part) ? RequestReader.ReadResponse(part)
                : part.Kind == PartKind.Data ? throw UnknownData(part)
                : throw A2AError.InvalidParams.Because("A task that waits for an answer takes no files. Send them with a new message.", part.Field));
        }

        return responses;
    }

    /// <summary>Gets the text of a message.</summary>
    internal static string ReadText(IReadOnlyList<InputPart> parts)
    {
        return string.Join("\n\n", parts.Where(static part => part.Kind == PartKind.Text).Select(static part => part.Value.GetString()));
    }

    private static bool IsResponse(InputPart part)
    {
        // Parameters such as a charset say nothing about JSON.
        return part.Kind == PartKind.Data && part.MediaType?.Split(';')[0].Trim().Equals(InteractionParts.ResponseType, StringComparison.OrdinalIgnoreCase) == true;
    }

    private static A2AException UnknownData(InputPart part)
    {
        return A2AError.ContentTypeNotSupported.Because("A data part has the media type " + InteractionParts.ResponseType + ".", part.Field + ".mediaType");
    }

    private static A2AException RefusedUrl(InputPart part)
    {
        return A2AError.ContentTypeNotSupported.Because("The agent does not fetch this URL. Send the file itself in a raw part.", part.Field + ".url");
    }

    private async ValueTask<UploadInput> UploadAsync(Principal principal, string workspaceId, InputPart part, CancellationToken cancellationToken)
    {
        Stream content = part.Kind == PartKind.Raw
            ? new MemoryStream(Decode(part), writable: false)
            : await resolver!.OpenAsync(principal, new Uri(part.Value.GetString()!, UriKind.Absolute), part.MediaType, cancellationToken).ConfigureAwait(false) ?? throw RefusedUrl(part);
        await using (content.ConfigureAwait(false))
        {
            try
            {
                return new UploadInput((await host.Artifacts.UploadAsync(principal, workspaceId, content, part.Filename, cancellationToken).ConfigureAwait(false)).Id);
            }
            catch (AgentHostException exception) when (exception.Is(HostCodes.UploadRejected))
            {
                throw A2AErrorMapper.Map(exception, part.Field);
            }
        }
    }

    // ProtoJSON writes the standard alphabet with padding, and readers take the one for URLs and no padding as well.
    private static byte[] Decode(InputPart part)
    {
        if (part.Value.TryGetBytesFromBase64(out byte[]? bytes))
        {
            return bytes;
        }

        string text = part.Value.GetString()!.Replace('-', '+').Replace('_', '/').TrimEnd('=');
        byte[] decoded = new byte[(text.Length / 4 * 3) + 3];
        return Convert.TryFromBase64String(text.PadRight((text.Length + 3) / 4 * 4, '='), decoded, out int count)
            ? decoded[..count]
            : throw A2AError.InvalidParams.Because("The content is not Base64.", part.Field + ".raw");
    }
}

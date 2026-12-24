// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.Ai;

namespace PowerSharp.Agents;

/// <summary>Lets a person review the outline that the model wants to build the deck from (FR-AGT-138).</summary>
internal static class OutlineReview
{
    private const string EditedPointer = "/editedArgs";

    internal static Question Ask(BuildFromOutlineTool tool, ApprovalRequest request, int slides, string? explanation)
    {
        string message = "The agent wants to build the deck from this outline. " + (slides == 0
            ? "The deck has no slides yet."
            : "It takes the place of " + (slides == 1 ? "the one slide" : "all " + slides.ToString(CultureInfo.InvariantCulture) + " slides") + " that the deck has now.");
        JsonElement outline = request.Arguments.GetProperty("outline"u8);
        var payload = new OutlineReviewPayload(outline, slides, request.DeckVersion, ApprovalDigest.Compute(request.Arguments, request.DeckVersion)) { Explanation = explanation };
        return new Question(InteractionKind.OutlineReview, "Build the deck from this outline?", message, ResponseSchemas.OutlineReview, payload)
        {
            Check = (response, cancellationToken) => CheckAsync(tool, response, cancellationToken),
        };
    }

    /// <summary>Gets the outline that the person put in the place of the one of the model, or <see langword="null"/>. Nothing else of the call can be edited.</summary>
    internal static JsonElement? GetEdited(JsonElement response)
    {
        return response.TryGetProperty("editedArgs"u8, out JsonElement edited) ? edited.GetProperty("outline"u8) : null;
    }

    private static async ValueTask<ResponseProblem?> CheckAsync(BuildFromOutlineTool tool, JsonElement response, CancellationToken cancellationToken)
    {
        return GetEdited(response) is { } edited && await tool.CheckOutlineAsync(edited, cancellationToken).ConfigureAwait(false) is { } error
            ? new ResponseProblem(EditedPointer + error.Pointer, error.Message)
            : null;
    }
}

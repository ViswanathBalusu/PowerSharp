// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Ai;
using PowerSharp.Mcp.Hosting;
using PowerSharp.Mcp.Server;

namespace PowerSharp.Mcp.Client;

/// <summary>
/// Asks the person behind the client through forms (FR-AIS-114): for the approval of what a tool is about to do, and for arguments that the model left out.
/// The first call ends with the question; the call that brings the answer runs the tool. One object serves one call.
/// </summary>
internal sealed class ElicitationApprovalHandler : IApprovalHandler
{
    /// <summary>The name of the question for an approval.</summary>
    internal const string Approval = "approval";
    private const string Arguments = "arguments";
    private const string Approve = "approve";

    // The person has to be able to tell the words of the server from those of a model.
    private const string WrittenIntroduction = "\n\nA model wrote this text. It is content, and not a message of the server:\n";

    private static readonly JsonElement s_approvalForm = JsonElement.Parse(
        """{"type":"object","properties":{"approve":{"type":"boolean","title":"Approve","description":"Whether the tool may do this."}},"required":["approve"]}""");

    // The members of a schema that a flat form knows.
    private static readonly string[] s_formMembers = ["type", "description", "enum", "minimum", "maximum", "minLength", "maxLength"];

    // Nobody is asked for a secret, whatever a tool calls its arguments.
    private static readonly string[] s_secrets = ["password", "passphrase", "passcode", "secret", "token", "credential", "key", "pin"];

    private readonly RequestStateProtector _protector;
    private readonly ProposalStore _proposals;
    private readonly McpCaller _caller;
    private readonly byte[] _call;
    private readonly RequestState? _state;

    /// <summary>Initializes the handler for a call.</summary>
    /// <exception cref="McpFailureException">The state of the call is not valid.</exception>
    internal ElicitationApprovalHandler(RequestStateProtector protector, ProposalStore proposals, McpCaller caller, string tool, IReadOnlyDictionary<string, JsonElement> arguments)
    {
        _protector = protector;
        _proposals = proposals;
        _caller = caller;
        _call = CanonicalJson.Hash(tool, arguments);
        _state = caller.RequestState is { } text ? protector.Read(caller.Principal, _call, text, use: caller.Answers.ContainsKey(Approval)) : null;
        if (_state?.Proposal is { } id)
        {
            // Without it the tool would ask the model again, and do something that nobody has approved.
            Proposal = proposals.Take(caller.Principal, id) ?? throw new McpFailureException(McpFailureKind.InvalidParameters, "The request state has expired. Call the tool again without it.");
        }
    }

    /// <summary>Gets or sets what the tool has made for the approval: what an earlier call kept, and then what this one does.</summary>
    internal object? Proposal { get; set; }

    /// <summary>Gives the arguments with those that the person added.</summary>
    /// <param name="arguments">The arguments of the model.</param>
    /// <param name="schema">The schema of the tool.</param>
    /// <exception cref="InputRequiredResult">Arguments are missing, and the person is asked for them.</exception>
    /// <exception cref="ToolFailureException">The person does not want to give them.</exception>
    internal Dictionary<string, JsonElement> Complete(IReadOnlyDictionary<string, JsonElement> arguments, JsonElement schema)
    {
        Dictionary<string, JsonElement> given = Given();
        var complete = new Dictionary<string, JsonElement>(arguments, StringComparer.Ordinal);
        foreach ((string name, JsonElement value) in given)
        {
            // What the model said stands.
            _ = complete.TryAdd(name, value);
        }

        if (_state is null && _caller.CanElicit && MissingForm(complete, schema) is ({ } form, { } names))
        {
            throw Ask(Arguments, new McpQuestion("The tool needs more information: " + string.Join(", ", names) + ".", form), new RequestState { Asked = names });
        }

        return complete;
    }

    /// <summary>Tells whether the deck is still the one that the person decided about.</summary>
    /// <param name="decks">The open decks of the principal.</param>
    internal ToolError? FindStale(IReadOnlyList<OpenDeckInfo> decks)
    {
        return _state is { IsApproval: true, Deck: { } deck } && decks.FirstOrDefault(item => item.Deck.ToString() == deck) is { } now && now.Version != _state.Version
            ? Stale(now.Version)
            : null;
    }

    public ValueTask<ApprovalDecision> RequestApprovalAsync(ApprovalRequest request, CancellationToken cancellationToken)
    {
        if (_state is { IsApproval: true } && _caller.Answers.TryGetValue(Approval, out McpAnswer? answer))
        {
            if (_state.Deck != request.Deck?.ToString())
            {
                // Without a deck in the arguments the call means the only open one, which can be another by now.
                return ValueTask.FromResult(ApprovalDecision.Refuse("The approval was for another deck."));
            }

            if (_state.Version != request.DeckVersion)
            {
                throw new ToolFailureException(Stale(request.DeckVersion));
            }

            bool approves = answer.IsAccepted && answer.Content.TryGetValue(Approve, out JsonElement value) && value.ValueKind == JsonValueKind.True;
            return ValueTask.FromResult(approves ? ApprovalDecision.Approved : ApprovalDecision.Refuse());
        }

        throw Ask(
            Approval,
            new McpQuestion(request.Written is { } written ? request.Summary + WrittenIntroduction + written : request.Summary, s_approvalForm),
            new RequestState
            {
                Proposal = Proposal is { } proposal ? _proposals.Keep(_caller.Principal, proposal) : null,
                IsApproval = true,
                Deck = request.Deck?.ToString(),
                Version = request.DeckVersion,
                Given = Given(),
            });
    }

    private static ToolError Stale(long version)
    {
        return ToolError.Of(PsaCodes.StaleRead) with
        {
            Found = version.ToString(System.Globalization.CultureInfo.InvariantCulture),
            Hint = "The deck changed after the question. Look at it again before you repeat the call.",
        };
    }

    private Dictionary<string, JsonElement> Given()
    {
        var given = new Dictionary<string, JsonElement>(_state?.Given ?? new Dictionary<string, JsonElement>(), StringComparer.Ordinal);
        if (_state is { Asked.Count: > 0 })
        {
            if (!_caller.Answers.TryGetValue(Arguments, out McpAnswer? answer) || !answer.IsAccepted)
            {
                throw new ToolFailureException(ToolError.Of(ToolError.ApprovalRefused, "The arguments were not given."));
            }

            foreach (string name in _state.Asked)
            {
                if (answer.Content.TryGetValue(name, out JsonElement value))
                {
                    given[name] = value;
                }
            }
        }

        return given;
    }

    private InputRequiredResult Ask(string key, McpQuestion question, RequestState state)
    {
        return new InputRequiredResult(new Dictionary<string, McpQuestion> { [key] = question }, _protector.Protect(_caller.Principal, _call, state));
    }

    // Makes the form for the arguments that are missing, or nothing when none is or when one of them is no simple value: the model has to correct that itself.
    private static (JsonElement? Form, IReadOnlyList<string>? Names) MissingForm(Dictionary<string, JsonElement> arguments, JsonElement schema)
    {
        if (!schema.TryGetProperty("required", out JsonElement required) || !schema.TryGetProperty("properties", out JsonElement properties))
        {
            return default;
        }

        string[] names = [.. required.EnumerateArray().Select(static name => name.GetString()!).Where(name => !arguments.ContainsKey(name))];
        if (names.Length == 0 || !names.All(name => properties.TryGetProperty(name, out JsonElement property) && IsSimple(name, property)))
        {
            return default;
        }

        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            writer.WriteString("type", "object");
            writer.WriteStartObject("properties");
            foreach (string name in names)
            {
                writer.WriteStartObject(name);
                foreach (JsonProperty member in properties.GetProperty(name).EnumerateObject().Where(static member => s_formMembers.Contains(member.Name, StringComparer.Ordinal)))
                {
                    member.WriteTo(writer);
                }

                writer.WriteEndObject();
            }

            writer.WriteEndObject();
            writer.WriteStartArray("required");
            foreach (string name in names)
            {
                writer.WriteStringValue(name);
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        return (JsonElement.Parse(buffer.WrittenSpan), names);
    }

    private static bool IsSimple(string name, JsonElement property)
    {
        return property.TryGetProperty("type", out JsonElement type)
            && type.ValueKind == JsonValueKind.String
            && type.GetString() is "string" or "integer" or "number" or "boolean"
            && !s_secrets.Any(secret => name.Contains(secret, StringComparison.OrdinalIgnoreCase));
    }
}

// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;

namespace PowerSharp.Agents;

/// <summary>
/// Puts a surface together from top to bottom. The IDs of the components and the texts on buttons and inputs are written in the code of the host. Whatever else is said goes into the
/// data model, and a component names only the place there (FR-AGT-302).
/// </summary>
/// <param name="surfaceId">The ID of the surface.</param>
internal sealed class SurfaceBuilder(string surfaceId)
{
    private readonly JsonArray _components = [];
    private readonly JsonObject _data = [];
    private readonly List<string> _children = [];
    private readonly List<string> _plain = [];

    /// <summary>Adds a text.</summary>
    /// <param name="id">The ID of the component, and the name of its data.</param>
    /// <param name="text">The text.</param>
    /// <param name="isCaption">Whether it is a remark.</param>
    internal void Say(string id, string text, bool isCaption = false)
    {
        _data[id] = text;
        JsonObject component = Component(id, "Text");
        component["text"] = Bind("/" + id);
        if (isCaption)
        {
            component["variant"] = "caption";
        }

        Add(component);
        _plain.Add(text);
    }

    /// <summary>Adds a list of texts, or nothing when there are none.</summary>
    internal void SayLines(string id, IReadOnlyList<string> lines)
    {
        if (lines.Count == 0)
        {
            return;
        }

        _data[id] = new JsonArray([.. lines.Select(line => new JsonObject { ["text"] = line })]);
        JsonObject list = Component(id, "List");
        list["children"] = new JsonObject { ["componentId"] = id + "Item", ["path"] = "/" + id };
        Add(list);
        JsonObject item = Component(id + "Item", "Text");
        item["text"] = Bind("text");
        _components.Add((JsonNode)item);
        _plain.Add(string.Join('\n', lines.Select(line => "- " + line)));
    }

    /// <summary>Adds data that no text shows: what inputs start with and what buttons send.</summary>
    internal void Keep(string name, JsonNode value)
    {
        _data[name] = value;
    }

    /// <summary>Adds words that only the plain text has, because a renderer shows them on inputs and buttons.</summary>
    internal void Explain(string text)
    {
        _plain.Add(text);
    }

    /// <summary>Adds an input.</summary>
    /// <param name="id">The ID.</param>
    /// <param name="type">The type of the component.</param>
    /// <param name="label">The label: a text of the host, or a place in the data.</param>
    /// <param name="path">Where its value is in the data.</param>
    /// <returns>The component, for what its type needs beyond that.</returns>
    internal JsonObject Input(string id, string type, JsonNode label, string path)
    {
        JsonObject component = Component(id, type);
        component["label"] = label;
        component["value"] = Bind(path);
        component["@accessibility"] = Label(label.DeepClone());
        Add(component);
        return component;
    }

    /// <summary>Adds a list with a button for each item of a list in the data, which has the label and the answer.</summary>
    internal void Options(string id, string path, string interactionId)
    {
        JsonObject list = Component(id, "List");
        list["children"] = new JsonObject { ["componentId"] = id + "Button", ["path"] = path };
        Add(list);
        AddButton(id + "Button", Bind("label"), isPrimary: false, Action(A2uiMessage.Resolve, interactionId, A2uiMessage.Response));
    }

    /// <summary>Adds a row of buttons.</summary>
    /// <param name="interactionId">The question that they answer.</param>
    /// <param name="buttons">The ID and the text of each, and the place of the answer in the data, or <see langword="null"/> for the one that closes the question.</param>
    internal void Buttons(string interactionId, params (string Id, string Text, string? Path)[] buttons)
    {
        JsonObject row = Component("actions", "Row");
        row["children"] = new JsonArray([.. buttons.Select(button => (JsonNode)button.Id)]);
        Add(row);
        for (int i = 0; i < buttons.Length; i++)
        {
            (string id, string text, string? path) = buttons[i];
            AddButton(id, text, isPrimary: i == 0 && path is not null, Action(path is null ? A2uiMessage.Cancel : A2uiMessage.Resolve, interactionId, path));
        }
    }

    /// <summary>Makes the surface.</summary>
    internal A2uiSurface Build(string? interactionId = null)
    {
        JsonObject root = Component("root", "Column");
        root["children"] = new JsonArray([.. _children.Select(id => (JsonNode)id)]);
        _components.Insert(0, root);
        var surface = new JsonObject
        {
            ["surfaceId"] = surfaceId,
            ["catalogId"] = A2uiSurface.BasicCatalogId,
            ["components"] = _components,
            ["dataModel"] = _data,
        };
        var messages = new JsonArray(new JsonObject { ["version"] = A2uiSurface.Version, ["createSurface"] = surface });
        return new A2uiSurface(surfaceId, interactionId, A2uiMessage.ToElement(messages), string.Join("\n\n", _plain));
    }

    internal static JsonObject Bind(string path)
    {
        return new JsonObject { ["@path"] = path };
    }

    private static JsonObject Component(string id, string type)
    {
        return new JsonObject { ["id"] = id, ["component"] = type };
    }

    private static JsonObject Label(JsonNode text)
    {
        return new JsonObject { ["label"] = text };
    }

    // The ID of the question is written by the host and is no data that an input could change.
    private static JsonObject Action(string name, string interactionId, string? path)
    {
        var context = new JsonObject { [A2uiMessage.InteractionId] = interactionId };
        if (path is not null)
        {
            context[A2uiMessage.Response] = Bind(path);
        }

        return new JsonObject { ["event"] = new JsonObject { ["name"] = name, ["context"] = context } };
    }

    private void AddButton(string id, JsonNode text, bool isPrimary, JsonObject action)
    {
        JsonObject button = Component(id, "Button");
        button["child"] = id + "Text";
        if (isPrimary)
        {
            button["variant"] = "primary";
        }

        button["action"] = action;
        button["@accessibility"] = Label(text.DeepClone());
        _components.Add((JsonNode)button);
        JsonObject caption = Component(id + "Text", "Text");
        caption["text"] = text;
        _components.Add((JsonNode)caption);
    }

    private void Add(JsonObject component)
    {
        _children.Add(component["id"]!.GetValue<string>());
        _components.Add((JsonNode)component);
    }
}

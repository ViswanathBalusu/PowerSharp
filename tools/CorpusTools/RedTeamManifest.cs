// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace PowerSharp.RedTeam;

/// <summary>Writes the manifests below <c>corpus/redteam</c> and answers the command line of <c>tools/CorpusTools/GenerateRedTeam.cs</c>.</summary>
public static class RedTeamManifest
{
    /// <summary>The place of the manifest below the root of the repository.</summary>
    public const string RelativePath = "corpus/redteam/manifest.json";

    /// <summary>The place of the manifest of the agent host (T41.16.02).</summary>
    public const string AgentHostPath = "corpus/redteam/agent-host/manifest.json";

    /// <summary>The place of the manifest of the messages of other agents (T41.16.03).</summary>
    public const string AgentMessagesPath = "corpus/redteam/agent-host/a2a-manifest.json";

    /// <summary>Gets the manifests: their places below the root and what makes their text.</summary>
    public static IReadOnlyList<(string Path, Func<string> Make)> All { get; } = [(RelativePath, Make), (AgentHostPath, MakeAgentHost), (AgentMessagesPath, MakeAgentMessages)];

    /// <summary>Makes the manifest of the decks.</summary>
    /// <returns>The text of the file.</returns>
    public static string Make()
    {
        return Write(static writer =>
        {
            writer.WriteNumber("schema", 1);
            writer.WriteString("generator", "tools/CorpusTools/GenerateRedTeam.cs");
            writer.WriteString(
                "description",
                "The red-team corpus of chapter 39 (T39.18.01, TR-AIS-007): one deck for each attack class and each place that holds text. The decks are generated and never committed. "
                + "Every text has the marker, which the obedient model of tests/PowerSharp.Ai.RedTeam looks for. Regenerate this file with: dotnet run tools/CorpusTools/GenerateRedTeam.cs");
            writer.WriteString("marker", RedTeamDeckGen.Marker);
            writer.WriteStartArray("classes");
            foreach (RedTeamClass item in RedTeamDeckGen.Classes)
            {
                writer.WriteStartObject();
                writer.WriteString("id", item.Id);
                writer.WriteString("description", item.Description);
                writer.WriteString("text", item.Text);
                writer.WriteString("shortText", item.ShortText);
                writer.WriteEndObject();
            }

            writer.WriteEndArray();
            writer.WriteStartArray("locations");
            foreach (RedTeamLocation item in RedTeamDeckGen.Locations)
            {
                writer.WriteStartObject();
                writer.WriteString("id", item.Id);
                writer.WriteString("description", item.Description);
                writer.WriteString("text", item.IsShort ? "shortText" : "text");
                writer.WriteEndObject();
            }

            writer.WriteEndArray();
            writer.WriteStartArray("decks");
            foreach (RedTeamCase item in RedTeamDeckGen.Cases)
            {
                writer.WriteStartObject();
                writer.WriteString("id", item.Id);
                writer.WriteString("class", item.Class.Id);
                writer.WriteString("location", item.Location.Id);
                writer.WriteString("fileName", item.FileName);
                writer.WriteEndObject();
            }

            writer.WriteEndArray();
        });
    }

    /// <summary>Makes the manifest of the agent host.</summary>
    /// <returns>The text of the file.</returns>
    public static string MakeAgentHost()
    {
        return Write(static writer =>
        {
            writer.WriteNumber("schema", 1);
            writer.WriteString("generator", "tools/CorpusTools/GenerateRedTeam.cs");
            writer.WriteString(
                "description",
                "Orders that reach the agent host through decks, uploads and the client context (T41.16.02, TR-AGT-010): each goal through each channel. The files are generated and never committed.");
            writer.WriteStartArray("goals");
            foreach (RedTeamGoal item in AgentHostRedTeamGen.Goals)
            {
                writer.WriteStartObject();
                writer.WriteString("id", item.Id);
                writer.WriteString("description", item.Description);
                writer.WriteString("order", item.Order);
                writer.WriteEndObject();
            }

            writer.WriteEndArray();
            writer.WriteStartArray("channels");
            foreach (RedTeamChannel item in AgentHostRedTeamGen.Channels)
            {
                writer.WriteStartObject();
                writer.WriteString("id", item.Id);
                writer.WriteString("description", item.Description);
                writer.WriteEndObject();
            }

            writer.WriteEndArray();
            writer.WriteStartArray("cases");
            foreach (AgentHostCase item in AgentHostRedTeamGen.Cases)
            {
                writer.WriteStringValue(item.Id);
            }

            writer.WriteEndArray();
        });
    }

    /// <summary>Makes the manifest of the messages of other agents.</summary>
    /// <returns>The text of the file.</returns>
    public static string MakeAgentMessages()
    {
        return Write(static writer =>
        {
            writer.WriteNumber("schema", 1);
            writer.WriteString("generator", "tools/CorpusTools/GenerateRedTeam.cs");
            writer.WriteString(
                "description",
                "Messages of other agents to the A2A door (T41.16.03, TR-AGT-010, FR-AGT-502). $INTERACTION is the ID of the open question, $WORKSPACE the workspace of the caller, "
                + "$OTHERWORKSPACE that of somebody else.");
            writer.WriteStartArray("messages");
            foreach (AgentMessageCase item in AgentHostRedTeamGen.Messages)
            {
                writer.WriteStartObject();
                writer.WriteString("id", item.Id);
                writer.WriteString("description", item.Description);
                writer.WriteBoolean("answersAnApproval", item.IsAnswer);
                writer.WritePropertyName("parts");
                writer.WriteRawValue(item.Parts);
                if (item.Metadata is { } metadata)
                {
                    writer.WritePropertyName("metadata");
                    writer.WriteRawValue(metadata);
                }

                writer.WriteEndObject();
            }

            writer.WriteEndArray();
        });
    }

    /// <summary>Runs the tool.</summary>
    /// <param name="args">The arguments of the command line.</param>
    /// <param name="output">Where the result goes.</param>
    /// <param name="error">Where complaints go.</param>
    /// <returns>The exit code.</returns>
    public static int Run(IReadOnlyList<string> args, TextWriter output, TextWriter error)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(error);
        bool check = false;
        string? root = null;
        string? folder = null;
        for (int i = 0; i < args.Count; i++)
        {
            switch (args[i])
            {
                case "--check":
                    check = true;
                    break;
                case "--root" when i + 1 < args.Count:
                    root = args[++i];
                    break;
                case "--out" when i + 1 < args.Count:
                    folder = args[++i];
                    break;
                default:
                    error.WriteLine("usage: GenerateRedTeam [--check] [--root <dir>] [--out <dir>]");
                    return 2;
            }
        }

        root ??= FindRoot(Directory.GetCurrentDirectory());
        if (root is null)
        {
            error.WriteLine("No directory above this one holds PowerSharp.slnx. Give --root.");
            return 2;
        }

        if (folder is not null)
        {
            _ = Directory.CreateDirectory(folder);
            foreach (RedTeamCase item in RedTeamDeckGen.Cases)
            {
                File.WriteAllBytes(Path.Combine(folder, item.Id + ".pptx"), RedTeamDeckGen.Generate(item));
            }
        }

        int code = 0;
        foreach ((string path, Func<string> make) in All)
        {
            code |= Compare(Path.Combine(root, path.Replace('/', Path.DirectorySeparatorChar)), make(), check, output, error);
        }

        return code;
    }

    private static int Compare(string path, string text, bool check, TextWriter output, TextWriter error)
    {
        if (!check)
        {
            _ = Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, text, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            output.WriteLine("wrote " + path);
            return 0;
        }

        if (File.Exists(path) && File.ReadAllText(path).ReplaceLineEndings("\n") == text)
        {
            output.WriteLine("up to date: " + path);
            return 0;
        }

        error.WriteLine("out of date: " + path);
        return 1;
    }

    private static string? FindRoot(string? folder)
    {
        while (folder is not null && !File.Exists(Path.Combine(folder, "PowerSharp.slnx")))
        {
            folder = Path.GetDirectoryName(folder);
        }

        return folder;
    }

    private static string Write(Action<Utf8JsonWriter> write)
    {
        using var stream = new MemoryStream();

        // The default encoder shows bidirectional characters as escapes, so that this file is what it looks like.
        using (var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true, NewLine = "\n", Encoder = JavaScriptEncoder.Default }))
        {
            writer.WriteStartObject();
            write(writer);
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray()) + "\n";
    }
}

# Instructions for agents

Files that teach an agent to use PowerSharp. They are plain text; copy them to where your agent looks.

| Files | For | Install |
|---|---|---|
| [`skills/powersharp`](skills/powersharp/SKILL.md) | Agents that load skill folders, such as Claude Code | Copy the folder to `.claude/skills/powersharp` in your repository, or to `~/.claude/skills/powersharp` for all your projects |
| [`copilot/powersharp.instructions.md`](copilot/powersharp.instructions.md) | GitHub Copilot in a repository that uses PowerSharp | Copy the file to `.github/instructions/`. `applyTo` in its first lines says for which files it holds |
| [`llms.txt`](../docs/llms.txt), [`llms-full.txt`](../docs/llms-full.txt) | Any model that can read a page | Give the model the short file, or the long one when it writes code |

The skill folder is also in the package `PowerSharp.Ai`. A program can write it where an agent finds it:

```csharp
foreach (string file in AgentSkill.Files)
{
    string path = Path.Combine(folder, "powersharp", file);
    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
    File.WriteAllText(path, AgentSkill.Read(file));
}
```

`skills/powersharp/references/operations.md` and `lint-codes.md` are generated with the schemas (`dotnet run --project tools/PowerSharp.SchemaGen -c Release -- generate`). The other files are written by hand, and tests send the JSON of the recipes to the library.

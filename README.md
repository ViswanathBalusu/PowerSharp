# PowerSharp

PowerSharp is an MIT-licensed .NET 10 library for creating, reading, editing, converting and rendering presentations in PPTX, PPT and ODP, and in PDF, XPS, SVG, images, HTML and Markdown. It uses only .NET and Microsoft-published packages, with an optional Rust rendering core. On top of the library sit an agent host, an agent server and a Svelte web app, so a person can build decks with an agent over AG-UI, A2A and MCP.

**Status: pre-release.** The library is in `src/`, and its API can still change before 1.0. Not every part of the specification is implemented yet; [STATUS.md](docs/backlog/STATUS.md) shows what is left.

## Packages

To convert files, install `PowerSharp.Conversion`. To get all the libraries with one reference, install `PowerSharp.All`. Each folder of [src](src) has a readme that says what its package does, and [docs/guides](docs/guides) explains the features.

## Documentation

- [Specification](docs/spec/README.md): chapters 00 to 41, architecture decisions and the standards baseline.
- [Backlog](docs/backlog/README.md): epics, stories and tasks. Progress and the next ready tasks are in [STATUS.md](docs/backlog/STATUS.md).
- [AGENTS.md](AGENTS.md): rules and the starting point for people and agents who implement the project.
- [Decisions](docs/decisions.md): owner decisions, made and pending.

## License

PowerSharp is licensed under the MIT License. See [LICENSE](LICENSE).

## Build

The build needs the .NET 11 SDK, which targets `net10.0` (decision [D-112](docs/decisions.md)). Run:

```bash
dotnet build PowerSharp.slnx -c Release
dotnet test PowerSharp.slnx
```

The `Aspose.Slides/` folder is not part of this repository and must never be opened, copied or committed.

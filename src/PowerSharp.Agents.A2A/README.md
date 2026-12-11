# PowerSharp.Agents.A2A

A2A (agent-to-agent) server adapter for the PowerSharp agent host. It needs the ASP.NET Core shared framework.

> **Status: pre-release skeleton.** This package currently contains no public API. Its API is planned for milestone M3; it follows chapter 41 (agent host and web app) of the PowerSharp specification.

## Install

```shell
dotnet add package PowerSharp.Agents.A2A
```

## Usage

The endpoint-mapping entry point is specified in chapter 41 and is not named yet. The adapter exposes an `AgentHost` to A2A clients.

## License

MIT. Third-party notices are in `THIRD-PARTY-NOTICES.md` in this package.

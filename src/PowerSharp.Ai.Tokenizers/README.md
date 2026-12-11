# PowerSharp.Ai.Tokenizers

Exact model tokenizers, built on `Microsoft.ML.Tokenizers`, for token budgets in `PowerSharp.Ai`. Optional: without it, token counts are estimated.

> **Status: pre-release skeleton.** This package currently contains no public API. Its API is planned for milestone M3; it follows chapter 39 (AI services and MCP) of the PowerSharp specification.

## Install

```shell
dotnet add package PowerSharp.Ai.Tokenizers
```

## Usage

There is nothing to call directly. Once the package is referenced, `PowerSharp.Ai` uses it to count tokens exactly.

## License

MIT. Third-party notices are in `THIRD-PARTY-NOTICES.md` in this package.

# PowerSharp.Extensions.Logging

A diagnostics sink that sends PowerSharp diagnostics to `Microsoft.Extensions.Logging`, so document problems show up in the logs of an ASP.NET Core or generic-host application. Optional: the other PowerSharp packages reference no logging framework.

> **Status: pre-release skeleton.** This package currently contains no public API. The sink is planned for milestone M3; it follows chapter 05 (diagnostics, limits and resources) of the PowerSharp specification and ADR-0011 (the logging bridge).

## Install

```shell
dotnet add package PowerSharp.Extensions.Logging
```

## Usage

There is nothing to call yet. Once released, you register the sink with your logger factory and PowerSharp reports each diagnostic as a log entry whose `EventId` carries the diagnostic code.

## License

MIT. Third-party notices are in `THIRD-PARTY-NOTICES.md` in this package.

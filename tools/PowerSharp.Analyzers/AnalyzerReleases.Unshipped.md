; Unshipped analyzer release
; https://github.com/dotnet/roslyn-analyzers/blob/main/src/Microsoft.CodeAnalysis.Analyzers/ReleaseTrackingAnalyzers.Help.md

### New Rules

Rule ID | Category | Severity | Notes
--------|----------|----------|-------
PSR001 | PowerSharp.Api | Error | Public non-sealed class without [ModelHierarchy] (API3)
PSR002 | PowerSharp.Api | Error | Public settable collection property (API4)
PSR003 | PowerSharp.Api | Error | Floating-point member named like a length or angle (API5)
PSR004 | PowerSharp.Api | Error | System.Drawing type in public API (API12)
PSR005 | PowerSharp.Api | Error | Public async method without CancellationToken (API6)
PSR006 | PowerSharp.Library | Error | Culture-sensitive number formatting or parsing (FR-CORE-300)
PSR007 | PowerSharp.Library | Error | Regex without a match timeout (NFR-NFR-173)

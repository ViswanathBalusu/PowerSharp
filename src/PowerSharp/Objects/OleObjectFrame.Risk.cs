// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Security;
using PowerSharp.Security.Risk;

namespace PowerSharp.Objects;

// The risk flags of the object (spec 32 FR-SEC-212, FR-SEC-213, T32.12.03).
public sealed partial class OleObjectFrame
{
    private OleObjectSource? _classifiedSource;
    private OleRiskFlags _riskFlags;

    /// <summary>
    /// Gets what a static look at the object found (FR-SEC-210, FR-SEC-213). The first read after a load or a change of <see cref="Source"/> examines at most
    /// 64 KiB of the data; nothing is run, activated or written to disk, and the target of a link is not opened. The flags are facts and no verdict:
    /// <see cref="OleRiskFlags.None"/> does not say that the object is safe.
    /// </summary>
    public OleRiskFlags RiskFlags
    {
        get
        {
            OleObjectSource source = _source;
            if (!ReferenceEquals(_classifiedSource, source))
            {
                _riskFlags = Classify(source);
                _classifiedSource = source;
            }

            return _riskFlags;
        }
    }

    /// <summary>Gets <see cref="RiskFlags"/> and keeps nothing: a scan or a lint rule changes no state of the deck.</summary>
    internal OleRiskFlags RiskFlagsForReading => ReferenceEquals(_classifiedSource, _source) ? _riskFlags : Classify(_source);

    /// <summary>Finds the flags with the whole data where the first bytes of a loaded part do not show everything. A removal asks for them, and nothing is kept.</summary>
    /// <returns>The flags.</returns>
    internal OleRiskFlags FindRiskFlagsOfWholeData()
    {
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(DiagnosticsSinks.Null));
        return OleRiskClassifier.ClassifyWhole(_source, scope);
    }

    private static OleRiskFlags Classify(OleObjectSource source)
    {
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(DiagnosticsSinks.Null));
        return OleRiskClassifier.Classify(source, scope);
    }
}

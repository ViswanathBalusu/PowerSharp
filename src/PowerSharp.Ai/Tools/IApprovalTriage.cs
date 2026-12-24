// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Threading;
using System.Threading.Tasks;

namespace PowerSharp.Ai;

/// <summary>
/// An approval handler that knows by itself which calls a person has to be asked about, and leaves the asking to a front end that can ask (FR-AGT-365). Without such a front end it is
/// called like any other handler, and refuses what needs a person.
/// </summary>
internal interface IApprovalTriage : IApprovalHandler
{
    /// <summary>Decides about a call without asking anybody.</summary>
    /// <param name="request">What the tool is about to do.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The decision, or none when a person has to be asked, and then the request as the person is to see it. Its deck can have another version than before.</returns>
    /// <exception cref="ToolFailureException">The call is not possible, whatever a person says.</exception>
    ValueTask<(ApprovalDecision? Decision, ApprovalRequest Request)> TriageAsync(ApprovalRequest request, CancellationToken cancellationToken);
}

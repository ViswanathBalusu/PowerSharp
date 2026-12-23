// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Ai;

namespace PowerSharp.Agents;

/// <summary>Is told what happens in the workspaces of all principals. It is called on the thread of whoever caused it and must be quick.</summary>
internal interface IWorkspaceObserver
{
    /// <summary>A deck was changed or saved. The change is in the shared state already.</summary>
    void OnCommit(Principal principal, SessionCommit commit);

    /// <summary>A principal has another workspace, one less, or one with another title.</summary>
    void OnListChange(Principal principal);
}

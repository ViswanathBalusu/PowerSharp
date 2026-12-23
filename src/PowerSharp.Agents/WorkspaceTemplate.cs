// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace PowerSharp.Agents;

/// <summary>A deck that a new workspace can start from. A client names it by its <see cref="Id"/> only (FR-AGT-021).</summary>
/// <param name="Id">The ID: 1 to 128 letters, digits, <c>-</c>, <c>_</c> and <c>.</c>, unique in the host.</param>
/// <param name="Name">The name that people see.</param>
/// <param name="Open">Opens the deck, in any format that a workspace can be made from. The host disposes the stream. It is called for each new workspace, concurrently.</param>
public sealed record WorkspaceTemplate(string Id, string Name, Func<CancellationToken, ValueTask<Stream>> Open);

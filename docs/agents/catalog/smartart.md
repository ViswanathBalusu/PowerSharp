# SmartArt codes

Every `PS18xx` diagnostic, `PSA18xx` operation error and `PSL18xx` lint rule of SmartArt ([spec 18](../../spec/18-smartart.md), FR-SMA-334), with what to do about it. Meanings are message templates: `{name}` stands for a value of the message. [The code reference](../../reference/codes.md) has the full entries.

## Diagnostics

| Code | Meaning | Remediation |
|---|---|---|
| [PS1801](../../reference/codes.md#ps1801) | A diagram part is missing, unreadable or of the wrong type ({reason}). Without its data model or a required part, the frame is kept as an UnknownGraphicFrame; an unreadable drawing or definition is missing from the diagram. The parts are preserved. | Open the file in the application that wrote it and save it again, or delete the frame and add the diagram anew. The parts are kept on save. |
| [PS1802](../../reference/codes.md#ps1802) | Data model structure repaired: no or several document points, a parOf cycle, an orphan node, a missing ptLst. Points: {points}. | Check the node tree of the diagram after loading; rewrite it with SetNodes if the repaired structure is not the intended one. |
| [PS1803](../../reference/codes.md#ps1803) | Duplicate model ID renumbered. Points: {points}. | No action is needed; the duplicates have new IDs. Read node refs again instead of using ones from the producing tool. |
| [PS1804](../../reference/codes.md#ps1804) | Dangling connection or transition reference removed, or a missing transition point created. Points: {points}. | Check the node tree of the diagram after loading; rewrite it with SetNodes if nodes are not where they belong. |
| [PS1805](../../reference/codes.md#ps1805) | The layout definition could not be evaluated; the cached drawing (or nothing) is rendered. | Change the diagram to a layout of the library with SetLayout, or keep the cached drawing by leaving the diagram unchanged. |
| [PS1806](../../reference/codes.md#ps1806) | {count} SmartArt diagrams were saved without a drawing, because theirs was stale or absent and no layout service was available. | Set SaveOptions.Layout to RenderingLayoutServices.Default so that the save lays the diagrams out, or call RefreshDrawing first. |
| [PS1807](../../reference/codes.md#ps1807) | No drawing part at load; the engine lays the diagram out when it is rendered. | No action is needed to render; call RefreshDrawing or save with a layout service to store a drawing in the file. |
| [PS1808](../../reference/codes.md#ps1808) | The SmartArt limit {limit} ({value}) was exceeded. | Split the content over several diagrams, or raise the named limit in the load options for trusted input. |
| [PS1809](../../reference/codes.md#ps1809) | A definition part is missing ({definitions}); the library definition named by the document point was substituted. | No action is needed if the library definition looks right; otherwise choose the intended layout or style and save. |
| [PS1810](../../reference/codes.md#ps1810) | An unknown or unsupported definition feature was approximated (algorithm, parameter value, style label, function value). | Compare the rendered diagram with the source application; choose a layout of the library if the difference matters. |
| [PS1811](../../reference/codes.md#ps1811) | A forEach@ref cycle was stopped. | Correct the forEach references of the custom layout definition so that none leads back to itself. |
| [PS1812](../../reference/codes.md#ps1812) | A constraint dependency cycle was broken. | Correct the constraints of the custom layout definition so that no value depends on itself. |
| [PS1813](../../reference/codes.md#ps1813) | Node text does not fit after all rules (node key, overflow in points). | Shorten the node text, enlarge the frame, or choose a roomier layout with SetLayout. |
| [PS1814](../../reference/codes.md#ps1814) | Animation targets of deleted or converted diagram elements were removed. | Add the animations again for the new shapes if the slide needs them. |
| [PS1815](../../reference/codes.md#ps1815) | A diagram part shared by several frames was split into per-frame copies. | No action is needed; each frame now edits its own copy. |
| [PS1816](../../reference/codes.md#ps1816) | Edits to the SmartArt diagram {frame} could not be written: {reason}. | Change the points of the data model (nodes, text, formats) instead of the shapes of the cached drawing, which a save leaves out after the data model was edited. The placeholder frame names the slide and the shape of the diagram; reason says what was not written. Reported once per diagram. |
| [PS1817](../../reference/codes.md#ps1817) | The SmartArt library entry {entry} has no definition in this build. | Choose an entry whose IsAvailable is true in SmartArtLibrary (Layouts, ColorStyles, QuickStyles), or pass a definition of your own. |

## Operation errors

| Code | Meaning | Remediation |
|---|---|---|
| [PSA1801](../../reference/codes.md#psa1801) | Target is not a SmartArt frame. | Use describe to find a shape with kind: "smartArt" |
| [PSA1802](../../reference/codes.md#psa1802) | Node key not found in this diagram. | Re-read the diagram; keys are listed in smartArt.nodes |
| [PSA1803](../../reference/codes.md#psa1803) | Unknown or unavailable layout. | found lists the closest available layout members |
| [PSA1804](../../reference/codes.md#psa1804) | Unknown color style or quick style. | expected lists the members |
| [PSA1805](../../reference/codes.md#psa1805) | Node tree invalid (size, depth, text length, top-level assistant). | Split content across diagrams or slides |
| [PSA1806](../../reference/codes.md#psa1806) | A top-level node cannot be promoted. | Use moveSmartArtNode to reorder |
| [PSA1807](../../reference/codes.md#psa1807) | The node has no previous sibling to demote under. | Move it after another node first |
| [PSA1808](../../reference/codes.md#psa1808) | A node cannot move under itself or its descendants. | Choose a parent outside the subtree |
| [PSA1809](../../reference/codes.md#psa1809) | Position out of range. | expected gives 0…count |
| [PSA1810](../../reference/codes.md#psa1810) | The operation does not apply to this layout. | found names the layout; suggests an organization-chart layout |
| [PSA1811](../../reference/codes.md#psa1811) | A layout service is required. | Load PowerSharp.Rendering or save once to refresh |
| [PSA1812](../../reference/codes.md#psa1812) | Unknown presentation shape name for this node. | expected lists the node's shape names |
| [PSA1813](../../reference/codes.md#psa1813) | Duplicate node id in a node tree. | Use each id once |
| [PSA1814](../../reference/codes.md#psa1814) | Unknown geometry preset. | expected lists preset names ([09]) |
| [PSA1815](../../reference/codes.md#psa1815) | The node has no picture shape in this layout. | Choose a picture layout with setSmartArtLayout |
| [PSA1816](../../reference/codes.md#psa1816) | Outline text has inconsistent indentation. | found gives the line number; indent each level by one unit |
| [PSA1817](../../reference/codes.md#psa1817) | The shape has no non-empty paragraphs to convert. | Add text first with setText |
| [PSA1818](../../reference/codes.md#psa1818) | The layout does not show every node (warning). | Choose a layout that shows them with setSmartArtLayout, or promote or delete the hidden nodes |

## Lint rules

| Code | Meaning | Remediation |
|---|---|---|
| [PSL1801](../../reference/codes.md#psl1801) | More top-level nodes than the layout's recommendedMaxNodes (identity table; 8 when unknown). | setSmartArtLayout to a same-category layout with higher capacity; duplicateSlide plus setSmartArtNodes to split |
| [PSL1802](../../reference/codes.md#psl1802) | Hidden nodes (count and keys). | setSmartArtLayout to a layout whose displayedDepth shows them; promoteSmartArtNode per hidden node |
| [PSL1803](../../reference/codes.md#psl1803) | Node with empty text. | setSmartArtNodeText, or deleteSmartArtNode |
| [PSL1804](../../reference/codes.md#psl1804) | Fitted font size below the minimum (default 10 pt). | setBounds with a larger frame; setSmartArtLayout to a roomier layout |
| [PSL1805](../../reference/codes.md#psl1805) | Node text overflows its shape at the rule floor (overflow in points). | setBounds with a larger frame; setSmartArtLayout |
| [PSL1806](../../reference/codes.md#psl1806) | Assistant in a layout that does not support assistants. | setSmartArtNodeAssistant false; setSmartArtLayout to OrganizationChart |
| [PSL1807](../../reference/codes.md#psl1807) | Node text longer than the word limit (default 15 words). | None (content decision) |
| [PSL1808](../../reference/codes.md#psl1808) | Drawing stale in a deck saved without the rendering package (viewers without a layout engine show an empty frame). | refreshSmartArtDrawing |
| [PSL1809](../../reference/codes.md#psl1809) | Per-node overrides on more than half of the nodes. | setSmartArtNodeFormat with reset per node; setSmartArtStyle |
| [PSL1810](../../reference/codes.md#psl1810) | Branch style declared in a layout that ignores it. | setOrgChartBranch null |

## Generic rules on SmartArt

`PSL3810` (missing alternative text) applies to a SmartArt frame as to any graphic: give it an alternative text with `setAltText`, or mark it decorative with `setDecorative`. Text that does not fit its shape is reported by `PSL1804` and `PSL1805`, with fixes for diagrams.

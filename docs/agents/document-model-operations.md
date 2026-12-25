# Document model operations

The operations on the deck itself, its slides, sections, layouts, comments and links (spec 07 section 12.3). Every operation is atomic: when it reports an error, nothing changes. The schema of each operation is `schemas/agent/operations/<name>.schema.json`; the error codes are in [PSA0701 to PSA0726](catalog/PSA07xx.md).

Each section has an operation and the entry that it gets in `operations` of the result. A test runs every example on the example deck and compares the result. The refs are those of that deck; read the refs of another deck from its `DeckView`.

## The example deck

A new deck (`Presentation.Create()`) on which this request was applied:

```json setup
{
  "ops": [
    { "op": "addSlide", "layout": { "type": "title" }, "placeholders": { "title": "Results", "subtitle": "Fourth quarter" }, "notes": "Start with the revenue." },
    { "op": "addSlide", "layout": { "type": "obj" }, "placeholders": { "title": "Revenue", "body": "Revenue grew 12%\nCosts fell 3%" } },
    { "op": "addSlide", "layout": { "type": "titleOnly" }, "placeholders": { "title": "Outlook" } },
    { "op": "addSection", "name": "Main", "firstSlide": "slide:256" },
    { "op": "addSection", "name": "Outlook", "firstSlide": "slide:258" },
    { "op": "addCustomShow", "name": "Short version", "slides": [ "slide:256", "slide:258" ] },
    { "op": "addCustomXmlPart", "xml": "<source xmlns=\"urn:example\"/>", "itemId": "6b1f3c1a-2a4e-4a57-9a1c-0d6f2f6b8d31" },
    { "op": "setTags", "target": "slide:257", "set": { "draft": "yes" } },
    { "op": "addComment", "slide": "slide:257", "text": "Check the total.", "author": { "name": "Ada Lovelace" } },
    { "op": "setHyperlink", "target": "slide:257/shape:2", "event": "click", "link": { "url": "https://example.com/" } },
    { "op": "importSlides", "source": { "handle": "other" }, "slides": "all", "layoutPolicy": "keepSourceFormatting" },
    { "op": "deleteSlide", "slides": [ "slide:259" ] }
  ]
}
```

The host opened a second new deck under the handle `other`; it has one slide, made with `{ "op": "addSlide", "layout": { "type": "title" }, "placeholders": { "title": "Appendix" } }, { "op": "setThemeColors", "colors": { "accent1": "#1F6FB2" } }`. The last two operations leave its master in the example deck, where no slide uses it.

The whole result of a request with one operation, here `setFirstSlideNumber`, with `lint` and `returnDiff` off:

```json response
{"status":"applied","isDryRun":false,"versionBefore":21,"versionAfter":23,"operations":[{"index":0,"op":"setFirstSlideNumber","id":null,"status":"applied","created":[],"changed":["deck"],"deleted":[],"diagnostics":[],"hasMoreDiagnostics":false,"data":null}],"errors":[],"hasMoreErrors":false,"lint":null}
```

## The deck

### setProperties

Sets the core, extended and custom properties. A value of `null` removes the property; what is left out stays. The type of a custom property follows from its JSON value, or is given as `{ "type": ..., "value": ... }`.

```json
{ "op": "setProperties", "core": { "title": "Quarterly results", "author": "Ada Lovelace" }, "extended": { "company": "Contoso" }, "custom": { "Reviewed": true, "Due": { "type": "dateTime", "value": "2026-12-31T12:00:00Z" } } }
```

Result:

```json result
{"index":0,"op":"setProperties","id":null,"status":"applied","created":[],"changed":["deck"],"deleted":[],"diagnostics":[],"hasMoreDiagnostics":false,"data":null}
```

### setSlideSize

Sets the slide size from a `preset`, or from `width` and `height`. `scaling` is `none` (the default), `ensureFit` or `maximize`. `resizeSlides` also stretches.

```json
{ "op": "setSlideSize", "preset": "screen4x3", "scaling": "ensureFit" }
```

Result:

```json result
{"index":0,"op":"setSlideSize","id":null,"status":"applied","created":[],"changed":["deck"],"deleted":[],"diagnostics":[],"hasMoreDiagnostics":false,"data":null}
```

### setFirstSlideNumber

Sets the number of the first slide, 0 to 9999.

```json
{ "op": "setFirstSlideNumber", "value": 0 }
```

Result:

```json result
{"index":0,"op":"setFirstSlideNumber","id":null,"status":"applied","created":[],"changed":["deck"],"deleted":[],"diagnostics":[],"hasMoreDiagnostics":false,"data":null}
```

### setPresentationSettings

Changes settings that are saved with the deck; what is left out stays.

```json
{ "op": "setPresentationSettings", "removePersonalInfoOnSave": true, "autoCompressPictures": false }
```

Result:

```json result
{"index":0,"op":"setPresentationSettings","id":null,"status":"applied","created":[],"changed":["deck"],"deleted":[],"diagnostics":[],"hasMoreDiagnostics":false,"data":null}
```

### setHeaderFooter

Shows, hides or sets the footer, slide number and date of the slides, notes pages or handouts in `scope`; `slides` limits it to some slides. Only notes and handouts have a header.

```json
{ "op": "setHeaderFooter", "scope": "slides", "footer": { "text": "Contoso" }, "slideNumber": { "visible": true }, "excludeTitleSlides": true }
```

Result:

```json result
{"index":0,"op":"setHeaderFooter","id":null,"status":"applied","created":[],"changed":["deck"],"deleted":[],"diagnostics":[],"hasMoreDiagnostics":false,"data":null}
```

### setSlideShowSettings

Says how the show runs. `range` is `"all"`, `{ "from": 1, "to": 2 }` or `{ "customShow": 0 }`.

```json
{ "op": "setSlideShowSettings", "mode": "kiosk", "kioskRestartSeconds": 300, "range": { "from": 1, "to": 2 } }
```

Result:

```json result
{"index":0,"op":"setSlideShowSettings","id":null,"status":"applied","created":[],"changed":["deck"],"deleted":[],"diagnostics":[],"hasMoreDiagnostics":false,"data":null}
```

### setViewProperties

Sets what an editor shows when it opens the deck: view, comments, grid and guides.

```json
{ "op": "setViewProperties", "showComments": false, "guides": { "view": "slide", "add": [ { "orientation": "vertical", "position": "3in" } ] } }
```

Result:

```json result
{"index":0,"op":"setViewProperties","id":null,"status":"applied","created":[],"changed":["deck"],"deleted":[],"diagnostics":[],"hasMoreDiagnostics":false,"data":null}
```

### setTags

Sets and removes tags, which are names with a text that no viewer shows, on the deck, a page or a shape.

```json
{ "op": "setTags", "target": "slide:257", "set": { "source": "crm" }, "remove": [ "draft" ] }
```

Result:

```json result
{"index":0,"op":"setTags","id":null,"status":"applied","created":[],"changed":["slide:257"],"deleted":[],"diagnostics":[],"hasMoreDiagnostics":false,"data":null}
```

### addCustomShow

Adds a custom show from slides in the order given. The new ID is in the custom shows of a `DeckView` at the level `full`.

```json
{ "op": "addCustomShow", "name": "Long version", "slides": [ "slide:256", "slide:257", "slide:258" ] }
```

Result:

```json result
{"index":0,"op":"addCustomShow","id":null,"status":"applied","created":[],"changed":["deck"],"deleted":[],"diagnostics":[],"hasMoreDiagnostics":false,"data":null}
```

### updateCustomShow

Renames a custom show or replaces its slides. `showId` names the show, because `id` is the correlation member of every operation.

```json
{ "op": "updateCustomShow", "showId": 0, "slides": [ "slide:257", "slide:258" ] }
```

Result:

```json result
{"index":0,"op":"updateCustomShow","id":null,"status":"applied","created":[],"changed":["deck"],"deleted":[],"diagnostics":[],"hasMoreDiagnostics":false,"data":null}
```

### deleteCustomShow

Deletes a custom show; its slides stay. Destructive.

```json
{ "op": "deleteCustomShow", "showId": 0 }
```

Result:

```json result
{"index":0,"op":"deleteCustomShow","id":null,"status":"applied","created":[],"changed":["deck"],"deleted":[],"diagnostics":[],"hasMoreDiagnostics":false,"data":null}
```

### addCustomXmlPart

Stores a well-formed XML document in the deck. Without `itemId` it gets a new ID.

```json
{ "op": "addCustomXmlPart", "xml": "<report xmlns=\"urn:example\"><year>2026</year></report>", "itemId": "0f8fad5b-d9cb-469f-a165-70867728950e" }
```

Result:

```json result
{"index":0,"op":"addCustomXmlPart","id":null,"status":"applied","created":[],"changed":["deck"],"deleted":[],"diagnostics":[],"hasMoreDiagnostics":false,"data":null}
```

### deleteCustomXmlPart

Deletes the custom XML part with an item ID. Destructive.

```json
{ "op": "deleteCustomXmlPart", "itemId": "6b1f3c1a-2a4e-4a57-9a1c-0d6f2f6b8d31" }
```

Result:

```json result
{"index":0,"op":"deleteCustomXmlPart","id":null,"status":"applied","created":[],"changed":["deck"],"deleted":[],"diagnostics":[],"hasMoreDiagnostics":false,"data":null}
```

## Slides

### addSlide

Adds a slide. `layout` is a layout ref, `{ "name": ... }`, `{ "type": ... }` or `{ "hint": ... }`, which says what the slide is for. `placeholders` fills text by role: `title`, `subtitle`, `body`, `body2` and so on, or `idx:N`. Without `position` the slide goes to the end of the section or deck.

```json
{ "op": "addSlide", "layout": { "hint": "bullets" }, "position": 1, "placeholders": { "title": "Costs", "body": "Travel fell 3%\nHosting rose 1%" }, "notes": "Explain hosting." }
```

Result:

```json result
{"index":0,"op":"addSlide","id":null,"status":"applied","created":["slide:260"],"changed":[],"deleted":[],"diagnostics":[],"hasMoreDiagnostics":false,"data":null}
```

### duplicateSlide

Copies a slide `count` times. Without `position` the copies follow it. Notes are copied unless `includeNotes` is false, comments only when `includeComments` is true.

```json
{ "op": "duplicateSlide", "slide": "slide:257" }
```

Result:

```json result
{"index":0,"op":"duplicateSlide","id":null,"status":"applied","created":["slide:260"],"changed":[],"deleted":[],"diagnostics":[],"hasMoreDiagnostics":false,"data":null}
```

### deleteSlide

Deletes slides. The diagnostics name what was changed with them, such as links to a deleted slide. Destructive.

```json
{ "op": "deleteSlide", "slides": [ "slide:258" ] }
```

Result:

```json result
{"index":0,"op":"deleteSlide","id":null,"status":"applied","created":[],"changed":["section:2"],"deleted":["slide:258"],"diagnostics":[{"code":"PSA0726","severity":"warning","message":"The section section:2 lost slide:258. The section is empty now.","ref":"section:2","jsonPointer":"/ops/0","expected":[],"found":null,"hint":"Warning: the operation changed which slides the named section holds. Move slides with `moveSlidesToSection`, or remove an empty section with `deleteSection`, if that is not wanted."}],"hasMoreDiagnostics":false,"data":null}
```

### moveSlide

Moves slides together to `position`, which counts from 0 the slides that are not moved. A slide can change its section by that, which is a warning.

```json
{ "op": "moveSlide", "slides": [ "slide:258" ], "position": 0 }
```

Result:

```json result
{"index":0,"op":"moveSlide","id":null,"status":"applied","created":[],"changed":["slide:258","section:1","section:2"],"deleted":[],"diagnostics":[{"code":"PSA0726","severity":"warning","message":"The section section:1 gained slide:258.","ref":"section:1","jsonPointer":"/ops/0","expected":[],"found":null,"hint":"Warning: the operation changed which slides the named section holds. Move slides with `moveSlidesToSection`, or remove an empty section with `deleteSection`, if that is not wanted."},{"code":"PSA0726","severity":"warning","message":"The section section:2 lost slide:258. The section is empty now.","ref":"section:2","jsonPointer":"/ops/0","expected":[],"found":null,"hint":"Warning: the operation changed which slides the named section holds. Move slides with `moveSlidesToSection`, or remove an empty section with `deleteSection`, if that is not wanted."}],"hasMoreDiagnostics":false,"data":null}
```

### setSlideHidden

Hides slides in the show, or shows them again.

```json
{ "op": "setSlideHidden", "slides": [ "slide:258" ], "hidden": true }
```

Result:

```json result
{"index":0,"op":"setSlideHidden","id":null,"status":"applied","created":[],"changed":["slide:258"],"deleted":[],"diagnostics":[],"hasMoreDiagnostics":false,"data":null}
```

### resetSlide

Gives the placeholders of slides the place, size and formatting of their layout again.

```json
{ "op": "resetSlide", "slides": [ "slide:257" ] }
```

Result:

```json result
{"index":0,"op":"resetSlide","id":null,"status":"applied","created":[],"changed":["slide:257"],"deleted":[],"diagnostics":[],"hasMoreDiagnostics":false,"data":null}
```

### setSlideName

Sets the name of slides. The name is not the title and no viewer shows it.

```json
{ "op": "setSlideName", "slides": [ "slide:257" ], "name": "Revenue" }
```

Result:

```json result
{"index":0,"op":"setSlideName","id":null,"status":"applied","created":[],"changed":["slide:257"],"deleted":[],"diagnostics":[],"hasMoreDiagnostics":false,"data":null}
```

### applyLayout

Gives slides another layout. Placeholders take the place that the new layout has for them unless `resetPositions` is false, and empty ones without a match go unless `removeEmptyUnmatched` is false.

```json
{ "op": "applyLayout", "slides": [ "slide:257" ], "layout": { "type": "twoObj" } }
```

Result:

```json result
{"index":0,"op":"applyLayout","id":null,"status":"applied","created":[],"changed":["slide:257"],"deleted":[],"diagnostics":[],"hasMoreDiagnostics":false,"data":null}
```

### setNotes

Writes the notes of a slide from `text` or `paragraphs`. `mode` is `replace` (the default) or `append`.

```json
{ "op": "setNotes", "slide": "slide:256", "text": "Thank the team.", "mode": "append" }
```

Result:

```json result
{"index":0,"op":"setNotes","id":null,"status":"applied","created":[],"changed":["notes:256","slide:256"],"deleted":[],"diagnostics":[],"hasMoreDiagnostics":false,"data":null}
```

### deleteNotes

Deletes the notes page of a slide. Destructive.

```json
{ "op": "deleteNotes", "slide": "slide:256" }
```

Result:

```json result
{"index":0,"op":"deleteNotes","id":null,"status":"applied","created":[],"changed":["slide:256"],"deleted":["notes:256"],"diagnostics":[],"hasMoreDiagnostics":false,"data":null}
```

### importSlides

Copies slides of another deck. The source is a deck that the host opened under a `handle`, or a `blob` that this deck holds. `layoutPolicy` says whether the slides take the layouts of this deck, bring their own or use `layout`. `replaceNotesMaster` also puts the notes master of the source in the place of the one here.

```json
{ "op": "importSlides", "source": { "handle": "other" }, "slides": [ "slide:256" ], "layoutPolicy": "matchDestination" }
```

Result:

```json result
{"index":0,"op":"importSlides","id":null,"status":"applied","created":["slide:260"],"changed":[],"deleted":[],"diagnostics":[],"hasMoreDiagnostics":false,"data":null}
```

## Sections

### addSection

Adds a section that starts at `firstSlide`, or an empty one at `index`.

```json
{ "op": "addSection", "name": "Details", "firstSlide": "slide:257" }
```

Result:

```json result
{"index":0,"op":"addSection","id":null,"status":"applied","created":["section:3"],"changed":["section:1"],"deleted":[],"diagnostics":[],"hasMoreDiagnostics":false,"data":null}
```

### renameSection

Renames a section.

```json
{ "op": "renameSection", "section": "section:2", "name": "Next steps" }
```

Result:

```json result
{"index":0,"op":"renameSection","id":null,"status":"applied","created":[],"changed":["section:2"],"deleted":[],"diagnostics":[],"hasMoreDiagnostics":false,"data":null}
```

### deleteSection

Deletes a section. Its slides go to the section before it unless `deleteSlides` is true. Destructive.

```json
{ "op": "deleteSection", "section": "section:2" }
```

Result:

```json result
{"index":0,"op":"deleteSection","id":null,"status":"applied","created":[],"changed":["section:1"],"deleted":["section:2"],"diagnostics":[{"code":"PSA0726","severity":"warning","message":"The section section:1 gained slide:258.","ref":"section:1","jsonPointer":"/ops/0","expected":[],"found":null,"hint":"Warning: the operation changed which slides the named section holds. Move slides with `moveSlidesToSection`, or remove an empty section with `deleteSection`, if that is not wanted."}],"hasMoreDiagnostics":false,"data":null}
```

### moveSection

Moves a section with its slides to `position` among the sections.

```json
{ "op": "moveSection", "section": "section:2", "position": 0 }
```

Result:

```json result
{"index":0,"op":"moveSection","id":null,"status":"applied","created":[],"changed":["section:2"],"deleted":[],"diagnostics":[],"hasMoreDiagnostics":false,"data":null}
```

### moveSlidesToSection

Moves slides into a section, to its `start`, its `end` or a position in it.

```json
{ "op": "moveSlidesToSection", "slides": [ "slide:257" ], "section": "section:2", "position": "start" }
```

Result:

```json result
{"index":0,"op":"moveSlidesToSection","id":null,"status":"applied","created":[],"changed":["slide:257","section:1","section:2"],"deleted":[],"diagnostics":[],"hasMoreDiagnostics":false,"data":null}
```

## Layouts and masters

### addLayout

Adds a layout to a master, with the placeholders of its type or as a copy of the layout `basedOn`.

```json
{ "op": "addLayout", "master": "master:2147483648", "type": "titleOnly", "name": "Heading only" }
```

Result:

```json result
{"index":0,"op":"addLayout","id":null,"status":"applied","created":["layout:2147483662"],"changed":[],"deleted":[],"diagnostics":[],"hasMoreDiagnostics":false,"data":null}
```

### renameLayout

Renames a layout.

```json
{ "op": "renameLayout", "layout": "layout:2147483655", "name": "Plain" }
```

Result:

```json result
{"index":0,"op":"renameLayout","id":null,"status":"applied","created":[],"changed":["layout:2147483655"],"deleted":[],"diagnostics":[],"hasMoreDiagnostics":false,"data":null}
```

### deleteLayout

Deletes a layout. When slides use it, `reassignTo` names the layout that they get. Destructive.

```json
{ "op": "deleteLayout", "layout": "layout:2147483654", "reassignTo": "layout:2147483651" }
```

Result:

```json result
{"index":0,"op":"deleteLayout","id":null,"status":"applied","created":[],"changed":["slide:258"],"deleted":["layout:2147483654"],"diagnostics":[],"hasMoreDiagnostics":false,"data":null}
```

### addPlaceholder

Adds a placeholder to a layout, in `bounds`.

```json
{ "op": "addPlaceholder", "layout": "layout:2147483655", "kind": "picture", "bounds": { "x": "1in", "y": "2in", "width": "5in", "height": "4in" }, "prompt": "Product photo" }
```

Result:

```json result
{"index":0,"op":"addPlaceholder","id":null,"status":"applied","created":["layout:2147483655/shape:5"],"changed":[],"deleted":[],"diagnostics":[],"hasMoreDiagnostics":false,"data":null}
```

### removeUnusedLayouts

Deletes the layouts that no slide uses, of all masters or of `masters`. A master keeps at least one layout. Destructive.

```json
{ "op": "removeUnusedLayouts", "masters": [ "master:2147483648" ] }
```

Result:

```json result
{"index":0,"op":"removeUnusedLayouts","id":null,"status":"applied","created":[],"changed":[],"deleted":["layout:2147483651","layout:2147483652","layout:2147483653","layout:2147483655","layout:2147483656","layout:2147483657","layout:2147483658","layout:2147483659"],"diagnostics":[],"hasMoreDiagnostics":false,"data":null}
```

### removeUnusedMasters

Deletes the masters that no slide uses. One that is marked to be preserved stays unless `ignorePreserve` is true. Destructive.

```json
{ "op": "removeUnusedMasters", "ignorePreserve": true }
```

Result:

```json result
{"index":0,"op":"removeUnusedMasters","id":null,"status":"applied","created":[],"changed":[],"deleted":["master:2147483660"],"diagnostics":[],"hasMoreDiagnostics":false,"data":null}
```

### deleteMaster

Deletes a master with its layouts. When slides use it, `reassignTo` names the master that they get. Destructive.

```json
{ "op": "deleteMaster", "master": "master:2147483660", "reassignTo": "master:2147483648" }
```

Result:

```json result
{"index":0,"op":"deleteMaster","id":null,"status":"applied","created":[],"changed":[],"deleted":["master:2147483660"],"diagnostics":[],"hasMoreDiagnostics":false,"data":null}
```

## Comments

### addComment

Adds a comment to a slide, to a shape on it or to a range of text. `storage` is `modern` or `legacy`.

```json
{ "op": "addComment", "slide": "slide:257", "text": "Which currency?", "author": { "name": "Grace Hopper", "initials": "GH" }, "anchor": "slide:257/shape:3" }
```

Result:

```json result
{"index":0,"op":"addComment","id":null,"status":"applied","created":["slide:257/comment:2"],"changed":[],"deleted":[],"diagnostics":[],"hasMoreDiagnostics":false,"data":null}
```

### replyToComment

Answers a comment.

```json
{ "op": "replyToComment", "comment": "slide:257/comment:1", "text": "Checked.", "author": { "name": "Grace Hopper" } }
```

Result:

```json result
{"index":0,"op":"replyToComment","id":null,"status":"applied","created":["slide:257/comment:2"],"changed":[],"deleted":[],"diagnostics":[],"hasMoreDiagnostics":false,"data":null}
```

### editComment

Replaces the text of a comment.

```json
{ "op": "editComment", "comment": "slide:257/comment:1", "text": "Check the totals." }
```

Result:

```json result
{"index":0,"op":"editComment","id":null,"status":"applied","created":[],"changed":["slide:257/comment:1"],"deleted":[],"diagnostics":[],"hasMoreDiagnostics":false,"data":null}
```

### resolveComment

Sets the state of a modern comment: `resolved` (the default), `active` or `closed`.

```json
{ "op": "resolveComment", "comment": "slide:257/comment:1" }
```

Result:

```json result
{"index":0,"op":"resolveComment","id":null,"status":"applied","created":[],"changed":["slide:257/comment:1"],"deleted":[],"diagnostics":[],"hasMoreDiagnostics":false,"data":null}
```

### deleteComment

Deletes a comment with its replies. Destructive.

```json
{ "op": "deleteComment", "comment": "slide:257/comment:1" }
```

Result:

```json result
{"index":0,"op":"deleteComment","id":null,"status":"applied","created":[],"changed":[],"deleted":["slide:257/comment:1"],"diagnostics":[],"hasMoreDiagnostics":false,"data":null}
```

### convertComments

Stores all comments as `modern` or `legacy` ones. What the other kind cannot hold is a warning. Destructive.

```json
{ "op": "convertComments", "to": "legacy" }
```

Result:

```json result
{"index":0,"op":"convertComments","id":null,"status":"applied","created":[],"changed":["deck"],"deleted":[],"diagnostics":[],"hasMoreDiagnostics":false,"data":null}
```

## Hyperlinks

### setHyperlink

Sets the click or hover link of a shape, or of a text, paragraph, run or range, whose runs are split at its ends. `link` is `null` to remove it, `{ "url": ... }`, `{ "slide": ... }` or an `action` with its members.

```json
{ "op": "setHyperlink", "target": "slide:257/shape:3/text/para:0@0..7", "event": "click", "link": { "slide": "slide:258" }, "tooltip": "To the outlook" }
```

Result:

```json result
{"index":0,"op":"setHyperlink","id":null,"status":"applied","created":[],"changed":["slide:257/shape:3/text/para:0"],"deleted":[],"diagnostics":[],"hasMoreDiagnostics":false,"data":null}
```

### removeHyperlinks

Removes the links of the whole `deck` or of refs; `trigger` limits it to `click` or `hover`. Destructive.

```json
{ "op": "removeHyperlinks", "scope": [ "slide:257" ], "trigger": "click" }
```

Result:

```json result
{"index":0,"op":"removeHyperlinks","id":null,"status":"applied","created":[],"changed":["slide:257"],"deleted":[],"diagnostics":[],"hasMoreDiagnostics":false,"data":null}
```

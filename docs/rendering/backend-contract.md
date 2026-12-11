# Display-list backend contract

Applies to `IDisplayListBackend` in `PowerSharp.Graphics.Backends` (spec 03 section 5: [03-display-list.md](../spec/03-display-list.md)).
This page records what a backend may rely on and what it must do with the constructs that the fallback planner leaves in the pages it
receives. Requirement: FR-DLS-101 (associated content), task T03.15.03.

## 1. Structure tags and associated content

A page that a backend receives holds structure as `BeginTag` / `EndTag` command pairs. The `TagId` of a `BeginTag` command
(`command.AsBeginTag().Tag`) indexes `page.Resources.Tags`; the entry is the `StructureTag` of the element. Until the tag table is closed
over `StructureTag` (the table is typed `object` for now), a backend reads it with a type test:

```csharp
if (page.Resources.Tags[command.AsBeginTag().Tag] is StructureTag tag)
{
    foreach (AssociatedContent item in tag.AssociatedContent) { /* item.MediaType, item.Bytes, item.Name */ }
}
```

`StructureTag.AssociatedContent` is the ordered list of payloads of the element (FR-DLS-101): a media type, the bytes and an optional
name for each. The typical payload is the MathML of a `Formula` element, with the media type `application/mathml+xml`.

### 1.1 What a backend receives

A backend that declares `BackendCapabilities.StructureTags` receives the tag with its associated content, unchanged: the same items in
the same order with the same bytes, because the planner copies the tag as it is. It sees the content at the `BeginTag` command of the
element; there is no separate call. The builder has already checked the item and list sizes against the limits of chapter 05, so a
backend does not check them again, and it never sees an item that was truncated.

| Backend | Associated content |
|---|---|
| PDF 2.0 | Writes each item as an associated file of the structure element: a file specification with `AFRelationship` and the item's media type as the `Subtype` of its embedded file stream, listed in the `AF` array of the structure element. The name of the item is the file name; an item without a name gets a name that the exporter derives from the role and the item's position. |
| HTML | Inlines an item with the media type `application/mathml+xml` as a `<math>` element of the formula, so that assistive technology reads it. Other media types have no inline form and are left out. |
| Formats without associated files or inline MathML (PDF before 2.0, XPS, SVG, EMF) | May ignore the items; the structure element itself is written when the format has structure. Whatever a backend leaves out is not an error. |

A backend that does not know how to write an item still writes the element and its other attributes (alternate text, actual text,
language, title, bounding box).

### 1.2 Backends without `StructureTags`

A backend that does not declare `BackendCapabilities.StructureTags` ignores associated content, without an error and without a
diagnostic of its own. The planner (spec 03 section 5.2) leaves out `BeginTag` and `EndTag` for it and reports the omission as `PS0302`
for the capability, so the tag, and with it the associated content, is not in the pages it gets: the tag is not copied into the table of
the rewritten page. A backend does not have to look for associated content when it does not declare the capability, and it must not
fail when a tag that it was not meant to see is present (a hand-written page that skipped the planner).

The rule holds for every backend, including the test backends: `RecordingBackend` keeps the page it receives, tags and payloads included
(or none, when it lacks the capability), and `NullBackend` counts commands and ignores the content.

## 2. Roles and reading order of structure elements

Requirement: FR-DLS-104, task T03.15.04.

### 2.1 Roles

`StructureRole` has the roles `Link` (23) and `Annot` (24) after `Note` (22). `Link` is the PDF/UA link structure element (an `a` element in
HTML); `Annot` is the annotation structure element. The numeric values are those of the binary format (`docs/formats/psdl.md`). A
backend maps the role to the structure type of its format; a format that has no such element writes the element as the nearest one
(for example a `Span`) and does not fail.

### 2.2 Reading order

`StructureTag.ReadingOrder` is an optional index, zero or more. It orders a structure element among its siblings, which are the
elements opened directly inside the same enclosing `BeginTag` scope (the elements at the top of the page have no enclosing scope and are
siblings of each other). Within one set of siblings the indices that are present are unique; two siblings with the same index are an
error of whoever built the tags, which `StructureTag.RequireUniqueReadingOrder` reports with an `ArgumentException` that names the two
positions.

An exporter orders the sibling structure elements of a parent by the index and falls back to drawing order:

1. the siblings that have an index come first, by ascending index; the indices need not be consecutive and need not start at 0;
2. the siblings without an index follow, in the order in which they were drawn;
3. when no sibling has an index, the order is the drawing order.

`StructureTag.OrderSiblings(siblings)` computes this: it takes the tags of the siblings in drawing order and returns the positions in
reading order, so an exporter keeps its own record of each sibling and only permutes it. The index changes the order of the structure
tree only, never the drawing order of the commands, so the pixels of a page do not depend on it. A backend without `StructureTags`
ignores the index together with the tag (section 1.2).

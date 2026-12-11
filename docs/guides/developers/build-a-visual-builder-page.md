---
title: Build a Visual Builder page on CMS 13
summary: Read an existing Visual Builder experience, make a new one (from scratch or from a blueprint), fill its sections and elements, check the draft and publish it when someone asks.
audience: developers
group: Change content
order: 30
written-for: 0.40.4
---

On CMS 13, a Visual Builder page is an experience: a page made of sections, where a section holds rows, a row
columns, and a column elements. Most sections and elements are inline blocks stored in the experience itself, so you
can't find them in the asset pane or address them by id. opticli reads the whole structure from the database, gives
every node its key, and writes through the CMS's own composition API. By the end of this guide you have read an
existing experience, made a new one, added sections and elements with their values and styles, checked the draft and
published it, with your coding agent or on your own.

The examples use an Alloy site on CMS 13 with Visual Builder types named `LandingExperience`, `TwoColumnSection` and
`TextElement`. Your site's types have their own names: step 1 shows how to find them.

> **Note:** This is for developers with the CLI. Editors' assistants (the MCP module) can read a composition but not
> change it yet.

## Before you start

- A CMS 13 site whose code has Visual Builder types: an experience type, and section and element types (blocks with
  the SectionEnabled or ElementEnabled composition behaviour).
- opticli 0.15.0 or newer, run from inside the site's repository. Reads need nothing running.
- For the writes (step 3 on): the site running through opticli, `opticli serve` (or your IDE with
  [IDE mode](https://github.com/Epinova/opticli/blob/main/docs/reference/cli/serve.md#running-the-site-from-your-ide-ide-mode)).
  `opticli serve --stop` stops it when you are done.
- For the agent part: `opticli skill install`. The skill teaches the agent to read a composition before changing it,
  to dry-run first, and to publish nothing unless you ask.

## Steps

### 1. See which types and styles the site has

```bash
opticli types --kind experience
opticli types --kind section
opticli types --kind element
```

```json
{"name":"TextElement","kind":"element","instances":1,"displayName":"Text element","inlineUses":6,
 "compositionBehaviors":["ElementEnabled"]}
```

For a section or element type, `instances` counts its shared blocks and `inlineUses` its inline ones in
experiences. An experience or section type with blueprints has `blueprints`, how many. `opticli type TextElement`
shows its properties, the C# class and its `displayTemplates`.

The styles a node can have are display templates, each with its own settings:

```bash
opticli display-templates --type TextElement
```

```json
[{"key":"textLook","name":"Text look","nodeType":"component","isDefault":true,
  "settings":[{"key":"color","name":"Color","editor":"select",
               "choices":[{"key":"plain","name":"Plain"},{"key":"accent","name":"Accent"}]}]}]
```

You give a template by its `key` and a setting as `key=choice`, such as `--template textLook --setting color=accent`.
Without `--type`, `display-templates` lists them all, also those for sections (`nodeType: section`) and rows.

### 2. Read an existing experience

Find the experiences, then read one:

```bash
opticli find --type LandingExperience
opticli get 104 --text
```

```text
ref:            104
type:           LandingExperience
name:           Alloy Meet launch
kind:           experience
version:        104_105
...
composition: outline, culture en
  section "Hero" [TwoColumnSection, inline] key f40e71ea-fdbd-4214-b2ea-3fe834b04376  template wide {background=dark}
    row "Hero row" key d9e83d41-4733-48f1-b484-162150e50347
      column "Hero column" key 45e77282-d581-4816-9d14-a7d2a2cd49e6
        element "Intro" [TextElement, inline] key 4cd69ec5-ebe0-4109-b638-451b98ea7bf3  template textLook {color=accent}
            Body:    <p>Meet your team where they are.</p>
            Heading: Welcome
  section "Body" [TwoColumnSection, inline] key f2a0fe69-3220-4f95-be86-479f151f721a
    row "Two columns" key a2b57331-ca02-4391-872f-b5e750fb8927
      column "Left" key d7b6c319-1587-4487-b707-d0b93722b5fb
        ...
      column "Right" key f2804643-da1b-4406-a1db-3b6dce1e197f
        element "Shared" [TextElement, shared 103 "Shared text" published] key e814e78a-7509-4af3-9933-9a4f6482cecf
```

`get` shows the composition instead of the two properties the CMS stores it in (`Layout` and `UnstructuredData`).
`opticli get 104 --fields composition --json` gives the same as JSON, with whole values: each node has `key`, `name`, `type`,
`displayTemplate` and `displaySettings`, an inline block has `inline: true` and its `properties`, and a shared block
placed by reference has `content` with its `ref`. A shared block's values are its own: `opticli get 103` reads them.

Two more fields can turn up:

- `missing: true` (in the text, "missing: its block isn't stored") is a node whose block isn't stored.
- `unplaced` lists stored blocks that no node shows.

The CMS ignores both. opticli shows them so nothing stored is hidden from you; they matter when you write the whole
composition back (see [If something goes wrong](#if-something-goes-wrong)).

To find where text or a shared block is, `search` and `where-used` name the section and element:

```bash
opticli search "Meet your team" --in strings
opticli where-used 103
```

Each match or usage has `section` and `element` with their `key`, `name` and `type`. `where-used --type TextElement`
adds a row with `inline: true` for the type's inline uses.

With the skill installed, ask your agent the same way:

```prompt
Show me the sections and elements of the Alloy Meet launch experience, with their display templates.
Which experiences use the shared text block 103, and in which section?
```

### 3. Make the experience

There are three ways to start, all with `create`. Dry-run first; each saves a draft.

**Empty**, to fill with `composition` commands in step 4:

```bash
opticli create /en/ --type LandingExperience --name "Spring campaign" --dry-run
opticli create /en/ --type LandingExperience --name "Spring campaign"
```

**From a blueprint.** Blueprints are templates the editors (or you) made in the CMS. Listings leave them out, so ask
for them:

```bash
opticli find --type LandingExperience --blueprints
opticli create /en/ --blueprint "Landing blueprint" --name "Spring campaign" --dry-run
```

The new page gets the blueprint's type, values and composition, in one language. `--blueprint` takes the blueprint's
name, ref or GUID.

**With a whole composition**, in the shape `get --fields composition` shows, from a file:

```json
{"sections": [
  {"type": "TwoColumnSection", "name": "Hero", "displayTemplate": "wide", "displaySettings": {"background": "dark"},
   "rows": [{"name": "Hero row", "columns": [
     {"name": "Hero left", "elements": [
       {"type": "TextElement", "name": "Spring intro",
        "properties": {"Heading": "Spring is here", "Body": "<p>New plans for the new season.</p>"}}]},
     {"name": "Hero right", "elements": [{"ref": "103", "name": "Shared text"}]}]}]}]}
```

```bash
opticli create /en/ --type LandingExperience --name "Spring campaign" composition=@spring.composition.json --dry-run
```

Nodes without a `key` are new; `type` makes an inline block with its `properties`, `ref` places a shared block.

The result has the new page's `ref` and `url` (where it will be once published), and `composition`, the nodes it
added: a section with its rows, columns and elements is one entry, with `holds` saying how many nodes came with it.
`get` shows the keys of all of them.

### 4. Add sections, rows, columns and elements

`composition <ref> add` adds one node at a time. A section goes in the experience, a row in a section, a column in a
row and an element in a column; `--in` names the parent and `--at` the position (zero-based; the end by default):

```bash
opticli composition 215 add section --type TwoColumnSection --name Offers --template wide --setting background=light
opticli composition 215 add row --in Offers --name "Offers row"
opticli composition 215 add column --in "Offers row" --name "Offers left"
opticli composition 215 add element --in "Offers left" --type TextElement --name "Offer text" Heading="Try Alloy Plan free" Body=@offer.html
opticli composition 215 add element --in "Offers left" --ref 103 --at 0
```

Add `--dry-run` to any of them to see the change without saving. Each saves a new draft version and lists what changed:

```json
{"ref":"215","version":"215_218","type":"LandingExperience","name":"Spring campaign","status":"checkedOut",
 "saved":true,"published":false,
 "composition":[{"change":"added","nodeType":"element","key":"0b6d2c3e-…","name":"Offer text","type":"TextElement",
                 "in":"5e1a77c0-…","at":0}], ...}
```

How nodes are named:

- A node is its key, or its name when only one node in the composition has it. Give rows and columns names that are
  unique in the page, or use the key from `get` or from the result's `composition`.
- A new section or element without `--name` gets its type's display name, so two of the same type share a name.
- `root` is the composition itself.

A whole section from a section blueprint, with its rows, columns and elements (with new keys):

```bash
opticli find --type TwoColumnSection --blueprints
opticli composition 215 add section --blueprint "Two-column intro" --name Intro --at 0
```

`move` and `remove` change the structure: `composition 215 move <node> --in <node> --at 0`, and
`composition 215 remove <node>` removes the node with everything in it. `--node '<json>'` adds a whole node, children
included, in `get`'s shape.

Before anything is saved, opticli checks the CMS's structure rules (an outline holds sections, a section rows, a row
columns, a column elements), that the type may stand there (a section type in the outline, an element type in a
column) and the display templates and settings against the site's. A mistake is a `usage` error that names the node.
The CMS validates the rest, such as required properties, on save (`validation`).

### 5. Set element values and styles

`composition <ref> set <node>` changes an inline block's values, the node's name and its styles:

```bash
opticli composition 215 set "Offer text" Heading="Try Alloy Plan free for 30 days" --dry-run
opticli composition 215 set "Offer text" --template textLook --setting color=accent
opticli composition 215 set Offers --setting background=dark
```

Only the properties you give change. `--setting key=` removes a setting and `--template ""` removes the template and
its settings. Values take the same syntax as `opticli set`: `Prop=value`, `Prop=@file.html` for rich text from a file,
or `--values '<json>'`. The result lists each changed field under the node, such as `properties.Heading` or
`displaySettings`.

A shared block's values are refused here: they belong to the block, and every page that places it shows the change.
Change them with `opticli set 103 Heading="..."`, after `where-used 103` tells you where else it shows.

With your agent, describe the page; it reads the types, dry-runs and builds it node by node:

```prompt
Make a Visual Builder page "Spring campaign" under the start page from the "Landing blueprint" blueprint. Add a
two-column section "Offers" with a text element in the left column: heading "Try Alloy Plan free", a short paragraph
about the 30-day trial, accent colour. Put the shared text block 103 in the right column. Save it as a draft; don't
publish.
```

### 6. Check the draft

```bash
opticli get 215 --version latest --text
opticli versions 215
```

`get` shows the published version by default, or the latest draft when the page was never published; `--version
latest` always shows the newest draft. Compare the tree with what you asked for: every section, row, column and
element, their names, styles and values. `versions` lists the drafts the commands saved (each `composition` command
saves a new version; a plan saves one, see below).

Then look at it in the CMS's edit view, where the draft is what an editor sees and can preview. A draft that should
go to an editor for review can go in a CMS project with `--in-project "<name>"` on `create` and `composition`
([Hand a batch of changes to editors as a project](hand-changes-to-editors-as-a-project.md)).

### 7. Publish it, when someone asks

```bash
opticli publish 215 --dry-run
opticli publish 215
```

`publish` checks the version first (the CMS validates required properties) and puts the whole draft live. A
`composition` or `create` command can also publish directly with `--publish`. A shared block placed in the page is
content of its own: when it has a draft too, publish it with `opticli publish <its ref>`.

## Build it in one plan

For a page you will build again (a test database, a seeded environment), put the steps in a plan. `create` takes
`"blueprint"` instead of `"type"`, and a `composition` step takes the command's fields:

```json
{
  "operations": [
    {"op": "create", "id": "spring", "parent": "/en/", "blueprint": "Landing blueprint", "name": "Spring campaign"},
    {"op": "composition", "ref": "$spring", "action": "add", "nodeType": "element", "in": "Left",
     "value": {"type": "TextElement", "name": "Offer text", "properties": {"Heading": "Try Alloy Plan free"}}},
    {"op": "composition", "ref": "$spring", "action": "set", "node": "Offer text",
     "value": {"displayTemplate": "textLook", "displaySettings": {"color": "accent"}}}
  ]
}
```

```bash
opticli apply spring.plan.json --dry-run
opticli apply spring.plan.json
```

`"in": "Left"` names a column the blueprint has (its name must be unique in the page, or use its key). The plan saves
one draft of the page: the composition steps save into the draft the `create` made. In the dry run,
composition steps on content the plan creates are `deferred`: they are checked when the plan runs. `"composition"` in a
`create`'s or `set`'s `properties` writes a whole composition instead. The plan format is in the
[skill reference](https://github.com/Epinova/opticli/blob/main/skill/reference.md#plans-apply).

## Change many nodes at once

To restructure a page, edit the composition as a whole: save the `composition` that `get` shows to a file, change
it, write it back.

```bash
opticli get 215 --version latest --fields composition --json | jq '.data.composition' > spring.composition.json
opticli set 215 composition=@spring.composition.json --dry-run
```

A node with a `key` keeps its block and gets only the properties you give; a node without one is new; nodes you leave
out are removed. Order, names and styles are set as written. `get`'s composition written back unchanged changes
nothing, so a dry run shows exactly what your edit does.

## Content variations

A content variation (for a campaign or an audience) is a version line of its own that stores only what it changes
over the published version. `versions` marks a variation's versions with `variation`, and `get 215 --variation <key>`
shows one. `set` and `composition` with `--variation <key>` change that variation instead of the page. Use it only
when you mean that variation; without it you change the page itself.

## If something goes wrong

| What you see | What to do |
|---|---|
| "2 nodes are named 'Left'" | Name the node by its key, from `get --fields composition` or the result of the `add` that made it. |
| "the composition has no node with the key or name …" | The hint lists the nodes. `get <ref> --version latest --text` shows them all with their keys; without `--version latest`, `get` shows the published version, without the nodes you added since. |
| "… can't stand in an experience's outline" | An element was added without `--in`. Elements go in a column: `--in <column>`. |
| "… can't be placed in a column" | The type isn't an element type. `opticli types --kind element` lists those; `opticli allowed-in <type>` says where a type can go. |
| "the site has no display template …", "the display template … is for …", "… isn't a choice of …" | The hint lists the templates or choices that fit. `opticli display-templates --type <type>` lists the templates a type can use, with their settings. |
| "… is shared content, placed here by reference" | A shared block's values are its own: `opticli set <its ref> ...`. |
| "unplaced lists stored items no node shows" or "a node whose block isn't stored (missing)" on a write-back | Leave `unplaced` and the `missing` nodes out of the file. The CMS ignores them anyway; unplaced blocks are dropped from the stored page. |
| "… where LandingExperience stores its Visual Builder composition" | `Layout` and `UnstructuredData` aren't set directly. Write `composition` instead. |
| A `conflict` (exit 5) on a write | Someone saved a newer version of the page in the meantime. Read the latest draft and run the command again. |
| `refused`: an empty composition on a language branch | Removing every node of an unpublished translation would delete the master branch's stored blocks. Keep a node, or publish the branch first. |

## Related

- [Hand a batch of changes to editors as a project](hand-changes-to-editors-as-a-project.md)
- [Find content and the code behind it](find-content-and-code.md)
- [Build a test database from scratch](../tests/build-a-test-database.md)
- Reference: [Visual Builder](https://github.com/Epinova/opticli/blob/main/docs/reference/cli/cms13.md#visual-builder),
  [Writing](https://github.com/Epinova/opticli/blob/main/docs/reference/cli/commands.md#writing-needs-opticli-serve),
  [Compositions in the skill reference](https://github.com/Epinova/opticli/blob/main/skill/reference.md#compositions-cms-13)

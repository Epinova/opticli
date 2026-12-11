# Guides

The documentation on the landing page, at https://epinova.github.io/opticli/guides/. It follows
[Diátaxis](https://diataxis.fr/): each page is one of four kinds, and doesn't mix them.

| Kind | Where | What it is |
|---|---|---|
| Tutorial | the `Start here` group of each audience | from nothing to a first result, on the reader's own site |
| How-to guide | the other guides, in a folder per audience | one task from start to finish, with the commands, prompts and results along the way |
| Explanation | [how-it-works/](how-it-works/) | why opticli works the way it does; no steps |
| Reference | [../reference/](../reference/), on GitHub | every command, flag, option, field and error, without walkthroughs |

A guide links to the reference for the details and to an explanation page for the why, instead of repeating them.
Explanation pages link to the guides and the reference. When a guide starts to explain at length, that part belongs
in an explanation page.

| Folder | Audience |
|---|---|
| [editors/](editors/) | CMS editors working on content with an AI assistant through the MCP module |
| [developers/](developers/) | developers using the opticli CLI, usually with a coding agent |
| [tests/](tests/) | developers giving Playwright and Node.js tests their content |
| [mcp/](mcp/) | developers installing, configuring and extending the MCP module in a site |
| [how-it-works/](how-it-works/) | everyone: the explanation pages |

## Format

Each guide is one Markdown file that starts with front matter:

```
---
title: Translate a page with your assistant
summary: One sentence saying what the reader gets done.
audience: editors
group: Work on content
order: 12
written-for: 0.30.0
---
```

- `audience` is the folder name; `order` sorts the guides within it on the index page.
- `group` (optional) puts the guide under a heading within its audience on the index page; the groups come in the
  order of their first guide. Each audience's first guide, the tutorial, is in `Start here`.
- `moved-from` (only for a guide that moved) lists its old addresses, comma-separated, such as
  `developers/playwright-seed-content`. The site keeps a page at each that sends readers on, so links to the old
  address keep working. Moving or renaming a guide always adds one; never remove it.
- `written-for` is the opticli version the guide was last checked against. Set it to the version being prepared
  whenever you update a guide.
- A how-to guide has `## Before you start`, `## Steps` (with a `###` per step), `## If something goes wrong` (a
  table: what you see, what to do) and `## Related`. An explanation page has no steps: headings for its ideas, and
  `## Related`.
- No top-level `#` heading (the title comes from the front matter) and no raw HTML. Use `##` and `###` headings,
  paragraphs, lists, tables, fenced code blocks and blockquotes (`> **Note:** …`).
- Fenced code blocks name their language: `bash`, `json`, `csharp`, `ts`, `text`, and `prompt` for something you type
  to an assistant.
- Link to the reference as `https://github.com/Epinova/opticli/blob/main/docs/reference/<area>/<page>.md#<heading-anchor>`
  and to other guides by relative path (`../mcp/custom-tools.md`); the site build rewrites those to the guide pages.
- Examples use the Alloy sample site and made-up hosts. Never a client's name, site or data.

Keeping the guides current is part of every change; see [AGENTS.md](../../AGENTS.md).

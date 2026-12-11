---
title: Reads, writes and the site agent
summary: Why opticli reads the database directly but writes through your running site, and what that means for you.
audience: how-it-works
order: 1
written-for: 0.40.4
---

opticli does two very different things. It answers questions about a site's content, and it changes that content. It
does them in two different ways, and most of what it can and can't do follows from that split.

```text
reads:   opticli ──fixed read-only SQL──▶ the site's CMS database
writes:  opticli ──HTTP on 127.0.0.1 + per-run token──▶ site agent inside your running site ──CMS API──▶ database
```

## Reads go straight to the database

A question such as "which pages use this block?" or "what does this page contain?" is a query on the CMS database.
opticli runs fixed, read-only SQL against it and decodes what it finds: ContentAreas, local blocks, links, rich text,
Visual Builder compositions. Content types come back with the C# class files and Razor views that define and render
them, found by scanning the site's source.

Reading this way has three consequences:

- **Nothing needs to run.** You can read a site that doesn't build, a database restored from production on a machine
  without the site's secrets, or a database the site isn't even pointed at. Reads are fast, and they don't start the
  site's code, so they can't trigger it either.
- **Reads see what is stored, not what code decides at runtime.** Rules that live only in code are read from the C#
  sources: `[AllowedTypes]` is parsed, not evaluated. Where the running site would answer differently, opticli says so,
  and some answers (who may create a type, say) come from the site when it runs.
- **Reads can't change anything.** The queries are fixed, and `opticli sql` takes a single SELECT, run in a transaction
  that is rolled back. That is also why reading production is possible at all.

## Writes go through the site

A write is never SQL. Saving content in Optimizely is more than a row in a table: there are versions, validation,
caches, events that the site's own code listens to, search indexing, URL segments. Only the CMS's own API does all of
that the way the edit UI does. So opticli writes through the running site, with the same API the edit UI uses.

To do that without changing your site, `opticli serve` starts the site's existing build output with a small assembly
loaded into it: the **site agent**. A .NET startup hook loads it, and it adds a few HTTP endpoints under `/_opticli/`
ahead of the site's own. The site's code and files stay as they are. With `opticli ide on`, the site you start from
your IDE loads the agent instead, so you can debug and write at once.

The site agent is careful about who it answers and where it writes:

- It answers only callers on the same machine (loopback) that send the token of that run, and only in `Development`.
- It pins the site to the database opticli reads, and refuses to start against any remote database except the
  development database you chose.
- It turns the site's scheduler off for the run, so the overdue jobs of a restored database don't all start at once.

Because writes go through the CMS, they behave as edits do: a save makes a draft, a publish is a separate step, the
CMS's access rules and validation apply, and the site's own event handlers run. opticli reports what those handlers
did (`siteChanges`), because a dry run can't predict it. Saves are attributed to the user `opticli`.

## One envelope for people and agents

Every command prints a table on a terminal and one JSON line when its output is redirected, as it is for a coding
agent or a script. Every item carries a `ref` that another command takes back. That is what lets an agent chain
`find`, `get`, `set` and `publish` without guessing, and what the npm package's typed methods are generated from.

## What this means for you

- To read, point opticli at a database. To write, run `opticli serve` (or IDE mode) first.
- When the site doesn't start, you can't write, but you can still read. The site needs what it always needs to start
  in `Development` (its secrets, its services); `opticli serve --logs` shows why it stopped.
- When a write fails validation, the CMS (or your site's own code) refused it, as it would in the edit UI. A dry run
  (`--dry-run`) shows that before anything is saved.
- When the database and the build disagree, reads still work, but writes may stop: see
  [Shared databases and drift](shared-databases-and-drift.md).

## Related

- [Get started with opticli on your site](../developers/get-started.md): a first read and a first draft.
- [Databases, environments and roles](databases-and-roles.md): which database opticli reads, and why production is
  only read.
- Reference: [serve and env](https://github.com/Epinova/opticli/blob/main/docs/reference/cli/serve.md#serve-and-env),
  including [how the injection works](https://github.com/Epinova/opticli/blob/main/docs/reference/cli/serve.md#how-the-injection-works),
  and [Output and files](https://github.com/Epinova/opticli/blob/main/docs/reference/cli/output.md#output-and-files).

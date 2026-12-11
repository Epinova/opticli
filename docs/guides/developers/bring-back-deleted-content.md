---
title: Find out what was deleted and bring it back
summary: Find a deleted page or block in the recycle bin with who deleted it, when and where it was, see what still points at it, and restore it to where it was.
audience: developers
group: Change content
order: 32
written-for: 0.40.4
---

Someone asks where a page went, or a teaser is gone from the front page. In the CMS, a delete moves content to the
recycle bin, with everything below it, and it stays there until the bin is emptied. opticli lists the bin with who
deleted each item, when, and the parent it had, so you can tell what happened without clicking through the edit UI. It
restores an item to where it was, as the edit UI's Restore does, after a dry run that says what comes back and what goes
live again. By the end of this guide the content is back, and you have checked what points at it.

## Before you start

- opticli 0.40.2 or newer, run from anywhere inside the site's repository.
- A database opticli can read: `opticli doctor` shows which one. Finding what was deleted is a read, so it works on a
  restored copy of production, or on production by name (`--db prod`, see
  [Environments](https://github.com/Epinova/opticli/blob/main/docs/reference/cli/databases.md#environments)).
- To restore: `opticli serve`, on your local database. A restore is a write and goes through the site.

The examples come from opticli's own test site, an Alloy site where a few pages and a teaser block were deleted with
opticli. That is why `deletedBy` says `opticli`, the user opticli saves as; on your site it names the editor.

## Steps

### 1. Find it in the recycle bin

```bash
opticli trash
```

```json
{"ref":"1263","guid":"56a046ec-1ef2-49fd-affc-b15bf4c41397","type":"ArticlePage","name":"Alloy Meet adds live captions","language":"en","status":"published","deletedBy":"opticli","deleted":"2026-10-21T09:11:21.953Z","originalParent":{"ref":"16","name":"Press Releases","type":"NewsPage","path":"Start / About us / News & Events / Press Releases","url":"/en/about-us/news-events/press-releases/"},"descendants":0}
{"ref":"1258","guid":"036bdb97-b59e-5fd5-8a21-ef9e530d58f6","type":"StandardPage","name":"Partners","language":"en","status":"published","deletedBy":"opticli","deleted":"2026-10-21T09:11:16.57Z","originalParent":{"ref":"5","name":"Start","type":"StartPage","path":"Start","url":"/en/"},"descendants":1}
{"ref":"1257","guid":"f5dc0c4c-9792-430a-ad4f-9eaca59fdd33","type":"TeaserBlock","name":"Alloy Track whitepaper teaser","language":"en","status":"published","deletedBy":"opticli","deleted":"2026-10-21T09:11:12.857Z","originalParent":{"ref":"62","name":"Alloy Meet","type":"SysContentAssetFolder","path":"SysContentAssets / Alloy Meet","url":"/contentassets/421f8f60ecdb4ab7a01f0c5454bdd521/"},"descendants":0}
```

```text
warning: originalParent was read from the database (`opticli serve` isn't running); restore asks the site, which can differ when the CMS maps its store differently.
```

(Trimmed.) Each row is something that was deleted, newest first:

- `deletedBy` and `deleted` (UTC) say who deleted it and when.
- `originalParent` is the parent it had, with its path and URL. The CMS stores it with every move, and `restore` puts
  the item back there. The teaser above was in a page's "For this page" folder, so its parent is that asset folder.
- `descendants` counts what was below it. That content was deleted with it and comes back with it; the bin lists only
  what was deleted, not what came along.
- `status` is the status it had. A `published` item goes live again when you restore it.

The warning is there because `serve` isn't running: the parent comes from the database's copy of what the CMS stored.
With `serve` running, `trash` asks the site, as `restore` does (`meta.source: agent`).

Narrow the list when the bin is long:

```bash
opticli trash --since 7d              # deleted in the last week (or a date: --since 2026-12-01)
opticli trash --by anna               # deleted by a user whose name contains "anna"
opticli trash --type TeaserBlock      # only content of that type
```

The list is paged, 50 at a time: pass `meta.next` as `--cursor` for more. To look inside the bin, list it as a tree;
on CMS 12 the recycle bin is content `2`, and every item in it has `deleted: true`:

```bash
opticli tree 2 --depth 1
```

### 2. Find something that went with its parent

`trash` lists only what was deleted. A page that was below a deleted page isn't listed, and `search` and `find` leave
the recycle bin out. If you know its id (from an old link, a log or `where-used`), ask for its ancestors:

```bash
opticli ancestors 1261
```

```json
{"ok":true,"data":[{"ref":"1",...,"type":"SysRoot","name":"Root",...},{"ref":"2",...,"type":"SysRecycleBin","name":"Recycle Bin",...},{"ref":"1258",...,"type":"StandardPage","name":"Partners",...,"childCount":1,"deleted":true}],...}
```

(Trimmed.) Page 1261 is in the bin because Partners (1258) above it was deleted. Restore 1258, and 1261 comes back with
it. `opticli children 1258` lists what is below a deleted item.

### 3. See what happened to it

```bash
opticli history 1258
```

```json
{"ok":true,"data":[{"when":"2026-10-21T09:11:16.587Z","by":"opticli","action":"delete","name":"Partners","from":{"ref":"5","name":"Start"},"to":{"ref":"2","name":"Recycle Bin"}},{"when":"2026-10-21T09:03:42.417Z","by":"opticli","action":"publish","version":"1258_1744","language":"en","name":"Partners","previousStatus":"previouslyPublished"},...],...}
```

(Trimmed.) `history` reads the CMS's change log: `delete` is a move to the recycle bin, with where it was moved `from`,
and the publishes before it. If it was moved before it was deleted, the `move` entries say from where. The Change Log
Auto Truncate job removes old entries, so on an older delete the log may be empty; `trash` still has who and when.

### 4. Check what still points at it

Content in the recycle bin is offline, but links to it and ContentArea items that show it stay where they are:

```bash
opticli where-used 1258
opticli where-used 1257 --pages
```

`where-used` lists the content that references it: the `property`, and the `kind` of reference (`contentArea`,
`richTextLink`, `link`, ...). With `--pages`, a block's rows go up through other blocks to the pages that show it. An
empty list means nothing references it.

Across the site, `links --broken` finds every link to content in the recycle bin, with `reason: deleted`:

```bash
opticli links --broken --kind content
```

If links point at it, restoring it mends them: they follow the content by id. If you decide not to restore it, those
links are what to fix; see [Find and fix broken links](find-and-fix-broken-links.md).

### 5. Dry-run the restore

```bash
opticli serve
opticli restore 1258 --dry-run
```

A dry run asks the site, which runs every check a restore makes: that the item is what was deleted, that the parent
is still there and outside the recycle bin, and that the parent's type allows it. It answers with:

- `parent`: where it goes, and `from`: `originalParent` (or `to`, when you gave `--to`).
- `originalParent`: the parent the CMS stored, also when `--to` overrides it.
- `descendants`: how many items come back with it.
- `restored: false` and `dryRun: true`.

The warnings say what goes live again: a page with a published version is live again at its URL below its parent, a
published block shows again wherever it is used, and the items below it that have a published version are live too.

Name it by id or GUID: content in the recycle bin has no URL, so a URL is `not_found`.

### 6. Restore it

```bash
opticli restore 1258
```

It moves back below its original parent with everything below it, and keeps its versions: what was published is live
at once, with no publish step. To put it somewhere else, give the parent:

```bash
opticli restore 1258 --to <parent-ref> --dry-run
```

A warning then says it goes below the parent you gave, not where it was. To undo a restore, delete it again:
`opticli delete 1258`.

Or let your coding agent do it. The skill tells it to dry-run first and to restore only when you ask:

```prompt
An editor says the Partners page disappeared from the site last week. Find out who deleted it and when, and
what links to it. If it is in the recycle bin, dry-run restoring it to where it was and tell me what would go live
again. Don't restore it until I say so.
```

### 7. Check the result

```bash
opticli get 1258
opticli url 1258
opticli trash --since 1d
```

`get` no longer says `deleted: true`, and `parent` is the parent it went back to. `url` gives its address again, and
`trash` doesn't list it. `opticli history 1258` now has a `restore` entry by `opticli`. Open the page on the served
address, or ask the editor to check it in the edit UI.

## How `delete` uses the recycle bin

`opticli delete` does what the edit UI's Delete does: it moves content, with everything below it, to the recycle bin.

```bash
opticli delete 1258 --dry-run
```

The output says how many `descendants` go with it, and lists the content that references it or anything below it
(`references`, `referenceCount`): those references would point into the recycle bin. A delete with references stops,
with a question on a terminal and a `conflict` (exit 5) elsewhere, until you pass `--ignore-references`. "For this
page" folders stay where they are, as in the CMS, and are there again if the item is restored. Start pages, site and
asset roots, and anything that contains them, can't be deleted.

## What opticli doesn't do

- **It never empties the recycle bin.** No command deletes content for good. The CMS's Automatic Emptying of Trash job
  does, and `opticli jobs run` refuses it without `--allow-destructive`; `serve` keeps the site's scheduler off, so it
  doesn't run on its schedule there. Once the bin is emptied, the content is gone: `trash` doesn't list it, and links
  to it are `reason: missing`. See [Check and run scheduled jobs](check-scheduled-jobs.md).
- **The MCP module doesn't restore.** An editor's assistant may move content to the recycle bin (when the site allows
  it), but bringing it back is refused, with the hint to restore it in the CMS edit UI, where the editor sees what
  comes back live.
- **It doesn't restore something on its own that was deleted with its parent.** That is a `usage` error naming the item
  to restore instead. Restore that, then move the item if it should go elsewhere.
- **It doesn't guess a parent.** When the stored parent is gone, or is in the recycle bin too, or the CMS has no record
  of it (`originalParent: null`), you choose: restore that parent first, or give `--to`.

On a shared development database, a restore is a write like any other: it stops on drift until confirmed (see
[Shared databases](https://github.com/Epinova/opticli/blob/main/docs/reference/cli/safety.md#shared-databases)), and
what you restore is back for everyone who uses that database. In production, restore in the edit UI.

## If something goes wrong

| What you see | What to do |
|---|---|
| `unreachable` (exit 4) on `restore` | A restore goes through the site. Start it with `opticli serve`; `opticli serve --logs --tail 40` shows why it didn't start. |
| `not_found` (exit 2) on `restore` with a URL | Content in the recycle bin has no URL. Use the `ref` or `guid` from `opticli trash`. |
| `usage` (exit 1): "is in the recycle bin because ... above it was deleted" | It was deleted with its parent. Restore the item the message names; this one comes back with it. |
| `conflict` (exit 5): "is in the recycle bin too" | Its original parent was deleted as well (`originalParent.deleted: true` in `trash`). Restore that parent first, or give `--to <parent>`. |
| `conflict` (exit 5): "no longer exists" | The original parent was deleted for good (`originalParent.missing: true`). Give `--to <parent>`. |
| `usage` (exit 1): "The CMS has no record of where ..." | `originalParent` is null. Give `--to <parent>`. |
| `validation` (exit 5), `details.reason: "restore"` | The parent's type doesn't allow the item's type there. Give `--to` with a parent that allows it, as for `move`. |
| `conflict` (exit 5): "is not in the recycle bin" | It was restored already, or never deleted. `opticli get <ref>` shows where it is. |
| It isn't in `trash` at all | It was deleted with a parent (step 2), or deleted for good when the bin was emptied. `opticli jobs log "Automatic Emptying of Trash"` shows when that job last ran. |

## Related

- [Writing](https://github.com/Epinova/opticli/blob/main/docs/reference/cli/commands.md#writing-needs-opticli-serve)
  in the reference: `delete`, `restore` and `move` out of the recycle bin.
- [Reading](https://github.com/Epinova/opticli/blob/main/docs/reference/cli/commands.md#reading): `trash`, `history`
  and `where-used`.
- [Safety model](https://github.com/Epinova/opticli/blob/main/docs/reference/cli/safety.md#safety-model): what
  `delete` and `restore` may do.
- [Find and fix broken links](find-and-fix-broken-links.md), for links to content in the recycle bin.
- [Check and run scheduled jobs](check-scheduled-jobs.md), for the job that empties the recycle bin.

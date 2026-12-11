---
title: Find and fix broken links
summary: List the broken links on the site, where each one is and why it is broken, from the CMS's own link check and the database, and fix them.
audience: developers
group: Maintenance
order: 51
written-for: 0.40.4
---

Editors move pages to the recycle bin, let campaigns expire and delete images, and the links to them stay behind in
rich text and ContentAreas all over the site. The CMS records every link on published content, and its Link
Validation job checks them, but its report shows one page of URLs at a time. opticli lists them all with the page,
the language and the property each is in, why it is broken, and for a block, the pages that show it. It also finds
broken links to content from the database alone, before the job has run. By the end of this guide you have the list,
and know how to fix each kind.

## Before you start

- opticli 0.40.0 or newer, run from anywhere inside the site's repository.
- A database opticli can read: `opticli doctor` shows which one. A restored copy of production has the job's results
  from production; reading production by name (`--db prod`) works too, as these are reads.
- To run the Link Validation job yourself: `opticli serve`, on your local database.

The examples come from opticli's own test site, an Alloy site with a page that has a link of each kind that breaks.

## Steps

### 1. See whether the job has run

```bash
opticli links --broken
```

On a database where the Link Validation job has never run, the answer starts with a warning:

```text
warning: The CMS's Link Validation job has never run here, so external links aren't checked (job: unchecked); links to content are checked from the database (source: database). Run it with: opticli jobs run "Link Validation".
```

Even then, the list isn't empty: opticli checks every link to content the way the job does, from the database. The
linked page, image or file is `missing` (deleted for good), `deleted` (in the recycle bin), `unpublished` (never
published, or scheduled for later) or `expired` (its stop-publish date has passed), and the row says `source:
database`. A link to a block in the recycle bin isn't broken: the CMS doesn't publish blocks on their own. External
links aren't checked from the database at all; for those you need the job. When it has run, the warning says when,
and how it ended.

### 2. Run the Link Validation job

```bash
opticli serve
opticli jobs run "Link Validation"
```

```json
{"job":"Link Validation","id":"6bce1827-f306-476a-b766-2b35838f6ea0","started":true,"status":"succeeded","duration":"1 min 32 s","message":"950 links were checked, 26 were broken."}
```

(Trimmed.) The job requests each external URL, five seconds apart per host, so it takes a while on a site with many
external links. On a restored production database, skip this step: the results are already in it.

### 3. List the broken links

```bash
opticli links --broken
```

```json
{"ref":"10257","name":"Broken links","type":"StandardPage","language":"en","property":"MainBody","path":"Start / Edge cases / Broken links","kind":"external","url":"https://alloy-broken.invalid/","broken":true,"source":"job","reason":"unreachable","job":"broken","linkStatus":"UnknownError","firstBroken":"2026-11-30T09:29:59.833Z","lastChecked":"2026-11-30T09:44:13.813Z"}
{"ref":"10257","name":"Broken links","type":"StandardPage","language":"en","property":"MainBody","path":"Start / Edge cases / Broken links","kind":"content","url":"~/link/6e0a3c1d4f3b4c558d0e2b7f5a9c1e52.aspx","target":"10256","targetName":"Expired link target","broken":true,"source":"database","reason":"expired","job":"broken","httpStatus":404,"linkStatus":"ProtocolError","firstBroken":"2026-11-30T09:29:59.807Z","lastChecked":"2026-11-30T09:44:13.773Z"}
{"ref":"1268","name":"Partner training","type":"StandardPage","language":"en","path":"Start / Partners / Partner training","kind":"external","url":"https://academy.example.com/alloy","broken":true,"source":"job","reason":"unreachable","job":"broken","linkStatus":"UnknownError","firstBroken":"2026-11-30T09:27:11.69Z","lastChecked":"2026-11-30T09:45:39.437Z"}
```

```text
warning: Link Validation last ran 2026-11-30 09:45 UTC (succeeded: 28 links were checked, 27 were broken); it has checked 953 of the 975 links looked at.
warning: 17 link(s) on content in the recycle bin left out (--under the recycle bin lists them).
```

(Trimmed.) Now `job` says what the job found, and the external links it couldn't reach are listed with `source:
job`: on CMS 12 `reason: unreachable` with the `linkStatus` it recorded, on CMS 13 `reason: http` with the HTTP status
(see the reference for an older CMS 13 link checker that records nothing for a host it can't reach). For a link to
content, `reason` still says why it is broken. The warnings say when the job last ran, and what was left out: links on
pages in the recycle bin aren't a problem until someone restores the page.

The links to content, as a table:

```bash
opticli links --broken --kind content --under 10257 --text
```

```text
ref    name          type          language  property         path                               kind     url                                           target  targetName                      broken  source    reason       job     httpStatus  linkStatus
-----  ------------  ------------  --------  ---------------  ---------------------------------  -------  --------------------------------------------  ------  ------------------------------  ------  --------  -----------  ------  ----------  -------------
10257  Broken links  StandardPage  en        MainBody         Start / Edge cases / Broken links  content  ~/link/6e0a3c1d4f3b4c558d0e2b7f5a9c1e52.aspx  10256   Expired link target             yes     database  expired      broken  404         ProtocolError
10257  Broken links  StandardPage  en        MainBody         Start / Edge cases / Broken links  content  ~/link/6e0a3c1d4f3b4c558d0e2b7f5a9c1e53.aspx  10254   Link target never published     yes     database  unpublished  broken  404         ProtocolError
10257  Broken links  StandardPage  en        MainBody         Start / Edge cases / Broken links  content  ~/link/6e0a3c1d4f3b4c558d0e2b7f5a9c1e54.aspx                                          yes     database  missing      broken  404         ProtocolError
10257  Broken links  StandardPage  en        MainContentArea  Start / Edge cases / Broken links  content  ~/link/6e0a3c1d4f3b4c558d0e2b7f5a9c1e51.aspx  10252   Link target in the recycle bin  yes     database  deleted      broken  404         ProtocolError
10257  Broken links  StandardPage  en        MainContentArea  Start / Edge cases / Broken links  content  ~/link/6e0a3c1d4f3b4c558d0e2b7f5a9c1e54.aspx                                          yes     database  missing      broken  404         ProtocolError
```

(Trimmed: `firstBroken` and `lastChecked`.) The job and the database agree here: the job recorded each as broken
(`job: broken`, a 404), and `reason` says why, which the job doesn't. A missing target has no `target`: there is
nothing left to name.

Narrow the list when it is long:

```bash
opticli links --broken --under /en/about-us/   # one part of the site
opticli links --broken --kind content          # content, external or image
opticli links --broken --since 7d              # found broken in the last week
```

### 4. Find the pages that show a block's broken link

A broken link in a shared block shows on every page that uses the block. `--pages` names them:

```bash
opticli links --broken --kind content --pages
```

```json
{"ref":"10260","name":"Block with a broken link","type":"EdgeContainerBlock","language":"en","property":"Items","path":"SysContentAssets / Broken links / Block with a broken link","kind":"content","url":"~/link/6e0a3c1d4f3b4c558d0e2b7f5a9c1e51.aspx","target":"10252","targetName":"Link target in the recycle bin","broken":true,"source":"database","reason":"deleted","job":"broken","httpStatus":404,"linkStatus":"ProtocolError","firstBroken":"2026-11-30T09:29:59.803Z","lastChecked":"2026-11-30T09:44:13.77Z","pages":[{"ref":"10257","name":"Broken links","language":"en","url":"/en/edge-cases/broken-links/"}]}
```

(Trimmed.) `pages` lists the pages (and other content) that show the block, with `via` when other blocks are in
between, as `where-used --pages` finds them.

### 5. Fix them

Each `reason` has its own fix:

| `reason` | Fix |
|---|---|
| `deleted` | Restore the content if it was deleted by mistake: `opticli restore <target>` (needs `opticli serve`). Otherwise remove or replace the link. |
| `expired`, `unpublished` | Publish the content again, or change its stop-publish date, if it should be online; otherwise remove the link. |
| `missing` | The content is gone for good: remove or replace the link. |
| `http`, `unreachable` | Check the URL in a browser. Replace it, or remove the link. |

To change the link itself, open the page in the edit UI, or ask your coding agent: it reads the property with
`opticli get <ref> --fields <property>` and writes the fix as a draft with `opticli set` (and a dry run first).
Publish it, and the CMS records the page's links again. Then run the job again and check that the list is shorter:

```bash
opticli jobs run "Link Validation"
opticli links --broken
```

## If something goes wrong

| What you see | What to do |
|---|---|
| Every external link is `job: unchecked` | The job has never run on this database: run it (step 2), or read a copy of production, which has its results. |
| A link you fixed in a draft is still listed | The CMS records links of published versions only. Publish the draft. |
| A link the job calls broken isn't broken from the database (or the other way round) | The job checks a link again only after 7 hours unless the content it links to changed; run it again. A site that sets `InternalLinkValidation` to `Request` has the job request each URL instead of asking the CMS, which can differ from the database's answer. |
| An external link to a host that doesn't exist is `job: skipped` on CMS 13 | `EPiServer.LinkAnalyzer` before 13.5 records no status for it, and the CMS doesn't call it broken either. Update the package. |

## Related

- [Broken links](https://github.com/Epinova/opticli/blob/main/docs/reference/cli/commands.md#broken-links) in the
  reference: every field and rule.
- [Scheduled jobs](https://github.com/Epinova/opticli/blob/main/docs/reference/cli/commands.md#scheduled-jobs):
  running the Link Validation job and reading its log.
- [Find content and the code behind it](find-content-and-code.md): `where-used` for one item.
- [Find out what was deleted and bring it back](bring-back-deleted-content.md): when a link is broken because its
  target is in the recycle bin.

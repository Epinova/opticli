---
title: Take content changes to production
summary: Make content changes in your local database, have your coding agent seal them as a plan for production, and run that plan yourself, in your own terminal, with a login only you have.
audience: developers
group: Databases and environments
order: 44
written-for: 0.40.4
---

You have built a campaign section, restructured a menu or fixed a batch of pages in your local database, usually with a
coding agent, and now production should have the same. opticli never lets an agent write to production. The agent
prepares the change: it works out what differs, checks it against your local site and against production (reading
only), and *seals* it as a plan. You read the plan and run one command in your own terminal, where you type the
database's name and a login that can write. The seal makes sure that what runs is what was checked: the same plan, the
same build, and production as it was when the plan was sealed.

This guide adds production once, keeps your local database a recent copy of it, seals a push and runs it, and covers
what a sealed plan won't do and what to do when a run stops.

## Before you start

- opticli 0.24.0 or newer, run from inside the site's repository. If you work with a coding agent, run
  `opticli skill install` so it knows the rules below.
- A local database (role `local`) that is a restored copy of production, with the site running on your build
  (`opticli serve`). See [Work on a restored production database](restored-production-database.md).
- A read-only login to production's database (`db_datareader`), which opticli saves, and a login that can write, which
  you only type at the run and which is never saved. A connection that signs in as you (integrated security, Microsoft
  Entra ID) needs no second login: the run writes as you.
- A build whose content model is production's: production runs this code, or you deploy it first. Content that needs a
  new page type, block type or property has to wait for the deploy.
- For media, and to avoid a restart afterwards: a site whose build has the CMS's Azure providers (`EPiServer.Azure` on
  CMS 12; `EPiServer.Blobs.Azure` and `EPiServer.Events.Azure` on CMS 13), and the connection strings of production's
  blob storage and Service Bus at hand when you run the plan.

## Steps

### 1. Add production once, read-only

Run this at your own terminal, not through the agent:

```bash
opticli db add prod --role prod
opticli doctor
opticli get /en/ --db prod --fields name
```

`db add` asks for the connection string (leave the password out) and then for the password, without showing it. Give
it the read-only login. `doctor` warns when a production entry's login can write. The `get` checks that reads work;
every response against production warns that it is production.

With the role `prod`, the database is only ever read: `serve`, every write and every dry run against it are refused
(exit 3, `details.reason: "prodDatabase"`), and it can't become the development database. A role belongs to the server
and database, so it holds in every project, and lowering it needs you at a terminal typing the database's name. The
full rules are in [Environments](https://github.com/Epinova/opticli/blob/main/docs/reference/cli/databases.md#environments).

### 2. Pull from production before you change anything

```bash
opticli serve
opticli sync pull --from prod --all --dry-run
opticli sync pull --from prod --all
```

The pull brings production's changes into your local database and records what production had. A push uses that
record to tell your changes from production's: content production changed since the last pull, or that was never
pulled from it, is left out. So pull first, and again before each push if editors are busy.

The first pull from a source takes a baseline and writes production's content over published local changes, so pull
before you start changing things, not after. [Pull content from staging into your local database](pull-from-staging.md)
covers pulling in detail; production works the same way.

### 3. Make the changes locally

Make the changes in your local database: the agent with opticli's write commands, or you in the local edit UI. Check
them on the local site.

```prompt
Add a "Spring campaign" article page under /en/about-us/, with a teaser block in its main content area, and publish
it locally. Don't touch production yet.
```

Publish what should be live. A push writes the published version: a newer local draft is left out and listed in
`drafts`, and content you never published goes to production as a draft.

### 4. Let the agent seal a push

When you are happy with the local result, ask the agent to prepare it:

```prompt
Prepare the spring campaign for production with opticli sync push, and give me the command to run.
```

It runs `sync push` with the content to push: one or more refs, each with everything below it, or `--site <name>` or
`--all`:

```bash
opticli sync push --to prod /en/about-us/spring-campaign/
```

The push compares your local content with production by GUID and builds a plan of what differs: content production
lacks is created (or restored from its recycle bin), content that differs is updated, content you moved is moved. Then
it checks the plan against your local site and seals it. It writes nothing to production:

```json
{"push":{"folder":"/home/you/alloy/push-AlloyProd-20261211-101500","steps":4,"created":[...],"updated":[...],
 "moved":[],"restored":[],"unchanged":38,"conflicts":[],"skipped":[],"media":[...],"dropped":[],"drafts":[]},
 "seal":{"seal":"7f3a9c1e0b7d4e55","summary":{"steps":4,...,"expiring":0},"leftovers":[],"notChecked":[...],...},
 "userCommand":"opticli apply /home/you/alloy/push-AlloyProd-20261211-101500/plan.json --db prod --seal 7f3a9c1e0b7d4e55"}
```

Before you go on, read what was left out:

- `conflicts`: production changed it since your last pull, or it was never pulled. Pull, then push again.
- `skipped`, with reasons: among them content with someone's unpublished changes in production (publish or discard
  them there first), and content whose parent production doesn't have.
- `media`: media is left out unless production already has it as it is. `--media` pushes it, with its files from the
  local site's blob folder, and the run then asks for production's blob storage. Or upload it in production's edit UI.
- `dropped`: values that refer to something production doesn't have.
- `seal.summary.expiring`: steps that set an expiry (`StopPublish`) that has passed. Published, that content goes
  offline.

The plan folder (`--out`, default `push-<database>-<time>`) must stay where it is until you have run the command.
`--languages en,sv` limits the push to those language branches.

### 5. Or seal a plan of your own

For a hand-written plan, or one `opticli export` wrote, the agent seals it with `apply`:

```bash
opticli apply spring.plan.json --dry-run --seal-for prod --update-existing
```

A sealed plan names content by GUID (or the `$id` of what it creates), never by id or URL, which name other content in
production, and gives what it creates a fixed GUID, here through `guidNamespace`. `opticli get <ref>` shows an item's
`guid`:

```json
{
  "guidNamespace": "3c9e4f12-7a5b-4d08-9b6e-1f2a3c4d5e6f",
  "operations": [
    {"op": "create", "id": "spring", "parent": "a1b2c3d4-0000-4000-8000-000000000001", "type": "ArticlePage",
     "name": "Spring campaign", "properties": {"TeaserText": "Alloy Plan, Track and Meet get a spring update."},
     "publish": true},
    {"op": "set", "ref": "a1b2c3d4-0000-4000-8000-000000000002",
     "properties": {"TeaserText": "New this spring: plan in half the time."}, "publish": true}
  ]
}
```

Unlike `sync push`, such a plan isn't compared with your last pull: with `--update-existing` it writes its values over
what production has now. The output and `data.userCommand` are the same as a push's `seal`.

### 6. Review before you run

The command shows counts, not values. Before you run it, read the plan (`plan.json` and the files beside it) and
review what the agent changed in the code: the run starts your build against production with the write login, so its
startup code, event handlers and configuration run there too (`notChecked` lists what the seal can't vouch for).
Don't change code or rebuild between the seal and the run: the run refuses a changed build.

### 7. Run it in your own terminal

Copy `userCommand` and run it yourself:

```bash
opticli apply /home/you/alloy/push-AlloyProd-20261211-101500/plan.json --db prod --seal 7f3a9c1e0b7d4e55
```

It checks the seal (the same plan bytes, the same build, this project, this database, under 24 hours old, not used),
shows what the plan does and asks for the database's name. Then it reads production again with the saved login and
asks for the write login:

```text
Sealed apply 7f3a9c1e0b7d4e55 to 'prod', a PRODUCTION database (role prod): 'AlloyProd' on 'sql.alloy.example.com'
  plan:    /home/you/alloy/push-AlloyProd-20261211-101500/plan.json (0 file(s)), unchanged since the seal
  ...
  never:   deletes, unpublish steps, access rights, Commerce data

Type the database's name, 'AlloyProd', to write this plan to it (Enter cancels): AlloyProd
The content model of 'prod' and the content the plan touches are as sealed.
The login to write with (used for this run only, never saved; the saved login only reads):
  User: alloy_writer
  Password (not shown):
...
Applied sealed plan 7f3a9c1e0b7d4e55 to 'prod' ('AlloyProd' on 'sql.alloy.example.com'): 4 step(s), 4 saved, 0 unchanged.
Restart needed: the servers of 'prod' weren't told (see the warning).
```

When the build has the CMS's Azure providers, the run also asks for production's event bus (a Service Bus connection
string, and the topic; Enter for none) and, when the plan uploads, for production's blob storage (a connection string
and the container; Enter cancels with the seal unused). Like the write login, they are typed at the run only and never
saved.

The run then starts your site against production for this run only, on `127.0.0.1`, serving only opticli's agent,
checks the plan against production once more and applies it. Typing the wrong name, or a write login the server
refuses, stops the run before anything is written, with the seal still unused. The run refuses without a terminal
(`details.reason: "sealNeedsTerminal"`), so an agent can't run it for you.

### 8. After the run

- **Restart production's site** when the result says `restartNeeded` (every instance; on DXP the environment's web
  app). Without the event bus, production's servers keep showing what they had cached: changed and moved content stays
  as it was, and new content is missing from menus and listings.
- **Check the media**: with `--media`, the result lists every uploaded file as found in production's blob storage
  (`media`).
- **Pull again** before the next push. The run doesn't update the pull's record, so content it wrote looks changed in
  production until you pull; the pull finds it the same on both sides.

## What a sealed plan does, and doesn't

| Does | Doesn't |
|---|---|
| Create, change, move, translate, publish and restore content, by GUID | Delete, unpublish, discard, change access rights |
| Upload media, with production's blob storage given at the run | Change Commerce data (prices, stock, markets, warehouses, catalog relations) |
| Publish where you published locally | Publish someone else's unpublished changes, or include their drafts of blocks |
| Accept content types and properties only production's database has (`leftovers`), without writing them | Use CMS projects, site definitions or languages, or remove a language branch |

Do the rest in production's edit UI, or in Commerce's own UI. Sealing refuses a plan with any of it (`refused`, exit 3,
`details.reason: "sealedPlan"`, every problem listed in `details.problems`), and the run's site refuses it again,
whatever it is sent. The full rules, the event bus and the blob storage are in
[Writing to production](https://github.com/Epinova/opticli/blob/main/docs/reference/cli/databases.md#writing-to-production).

## Content model differences

Sealing compares production's content types and properties with your build's, both ways, and your local site's code
with its own database. Any difference is a `conflict` (exit 5, `details.reason: "modelDiffers"`, listed in
`details.differences` or `details.drift`): deploy this build to production first, or check out what production runs,
`opticli serve --build`, and seal again.

One kind is accepted: types and properties only production's database has, left by code that was removed or by newer
code in production. The seal records them by name in `leftovers`, the run shows them before you type anything, and the
plan may not write them. If the run's site finds any other difference, it stops before writing (`driftNotSealed`).

## If something goes wrong

| What you see | What to do |
|---|---|
| `refused` (exit 3), `prodDatabase` | A write, dry run or `serve` named production. Writes go through a seal: `sync push --to prod` or `apply --dry-run --seal-for prod`. |
| `refused` (exit 3), `sealValidation` | The development database isn't `local`. Seal from your local copy of production; `opticli db list` shows the roles. |
| `refused` (exit 3), `sealTarget` | `--to`, `--seal-for` or the run's `--db` names a database that isn't `prod`, or another one than the seal's. Use the name the seal was made for. |
| `refused` (exit 3), `sealedPlan` | The plan has a step a sealed apply doesn't run, a ref by id or URL, or a create without a fixed GUID. Fix the plan; do the rest in production's edit UI. |
| `conflict` (exit 5), `modelDiffers` | Your build and production differ. See [Content model differences](#content-model-differences). |
| A refusal that names `opticli ide on` | The build is from IDE mode. `opticli ide off`, rebuild, seal again. |
| Items in `conflicts` | Production changed them since your last pull. Pull, then push again. If the pull lists them as conflicts too, both sides changed: `--overwrite-local` takes production's version, then make your change again on top. |
| Items in `skipped` with "unpublished changes" | Someone has a draft in production. Have it published or discarded there, then push again. |
| `usage` (exit 1), "Not confirmed" | The database's name wasn't typed as shown. Nothing was written; run the command again. |
| `login_failed` (exit 4) at the run | The write login was refused. Nothing was written and the seal is unused; run it again with the right login. |
| `conflict` (exit 5), `sealExpired`, `planChanged`, `buildChanged` | The seal is older than 24 hours, or the plan or the build changed since. Have the agent seal again. |
| `conflict` (exit 5), `productionChanged` | Production changed since the seal (`details.changes`). Pull, then push again. |
| `conflict` (exit 5), `driftNotSealed` | The run's site found a model difference the seal didn't accept: production or the build changed since (a deploy, admin mode). Nothing was written, but the seal is used: seal again. |
| `refused` (exit 3), `eventBus` or `blobStorage` | The event bus topic or the blob container you typed wasn't found or couldn't be checked, and nothing was written. Check the connection string and the name (or press Enter for no event bus), and run again; if the message doesn't say the seal is still unused, seal again. |
| `conflict` (exit 5), `blobMissing` | The run saved, but uploaded files aren't confirmed in production's blob storage. Check them in production's edit UI and upload them again there where they are missing. |
| `refused` (exit 3), `sealUsed` | A seal runs once. If its run didn't finish, pull and have the agent seal again. |
| The run stopped part way | The error lists what was saved. Its undo hints are for a development database, which production refuses: undo in production's edit UI, or pull and push again. Check `restartNeeded` in the error's details. |
| Changes don't show on the live site | The run had no event bus: restart production's site, every instance. |

## Related

- [Pull content from staging into your local database](pull-from-staging.md)
- [Work on a restored production database](restored-production-database.md)
- [Writing to production](https://github.com/Epinova/opticli/blob/main/docs/reference/cli/databases.md#writing-to-production)
- [Environments](https://github.com/Epinova/opticli/blob/main/docs/reference/cli/databases.md#environments)
- [Pulling content from another environment](https://github.com/Epinova/opticli/blob/main/docs/reference/cli/databases.md#pulling-content-from-another-environment)
- [Safety model](https://github.com/Epinova/opticli/blob/main/docs/reference/cli/safety.md#safety-model)

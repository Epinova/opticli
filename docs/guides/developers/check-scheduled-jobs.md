---
title: Check and run scheduled jobs
summary: See whether a scheduled job ran and how it ended, read its log, and run, stop or reschedule it on your local site without setting off every other job.
audience: developers
group: Maintenance
order: 52
written-for: 0.40.4
---

"Did the nightly import run last night, and how did it end?" The answer is in the CMS's job tables, and the admin UI
shows a job's history one job at a time. opticli reads every job's schedule, last run and log from the database, so you can answer
without starting the site, also on a restored copy of production. When you want to run a job yourself, it runs it
through your local site, waits for it and ends with how it went, while the site's scheduler stays off so no other job
starts behind your back. By the end of this guide you know how the job ended, and how to run it again.

## Before you start

- opticli 0.15.0 or newer, run from anywhere inside the site's repository.
- A database opticli can read: `opticli doctor` shows which one. Reading jobs and their logs needs nothing running. A
  restored copy of production has production's job log up to the backup; reading production by name (`--db prod`, see
  [Environments](https://github.com/Epinova/opticli/blob/main/docs/reference/cli/databases.md#environments)) works
  too, as these are reads.
- To run, stop or reschedule a job: `opticli serve`, on your local database.

The CMS job examples come from opticli's own Alloy test site. The examples for "Product import", a site's own nightly
import job, are made up to show what such a job looks like; Alloy has none.

## Steps

### 1. List the jobs

```bash
opticli jobs
```

```json
{"id":"a42f6137-0bcf-4a88-bbd3-0ef219b7eafa","name":"Automatic Emptying of Trash","enabled":true,"schedule":"every 1 week","nextRun":"2026-09-30T00:30:00Z","overdue":true,"running":false,"stoppable":true,"class":"EPiServer.Util.EmptyWastebasketJob"}
{"id":"6bce1827-f306-476a-b766-2b35838f6ea0","name":"Link Validation","enabled":true,"schedule":"manual","running":false,"stoppable":true,"class":"EPiServer.LinkAnalyzer.LinkValidationJob"}
{"id":"17f4a400-75e5-4449-a0ae-c44bfa50a213","name":"Publish Delayed Content Versions","enabled":true,"schedule":"every 1 hour","nextRun":"2026-10-21T10:00:00Z","overdue":true,"lastRun":"2026-10-21T09:17:52.103Z","lastStatus":"succeeded","lastMessage":"Nothing was published.","running":false,"stoppable":true,"class":"EPiServer.Util.DelayedPublishJob"}
```

(Trimmed.) Each job has:

- `enabled`, `schedule` (`every 1 hour`, or `manual`) and `nextRun` (UTC). `overdue: true` means it is enabled and
  its next run has passed: a scheduler starts it as soon as it runs.
- `lastRun`, `lastStatus` (`succeeded`, `failed`, `cancelled`, `unableToStart`, `aborted`) and `lastMessage`, the
  last run's message on one line. A job that never ran has none of them.
- `running`: `true`, `false`, or `"stale"` when the process that ran it stopped pinging. `stoppable` says whether
  its class can be stopped.
- `class`, and for a job in the site's own code, `source`: the file and line of its class.

Your own import looks like this:

```json
{"id":"...","name":"Product import","enabled":true,"schedule":"every 1 day","nextRun":"2026-12-11T02:00:00Z","overdue":true,"lastRun":"2026-12-10T02:04:31.2Z","lastStatus":"failed","lastMessage":"The product feed at https://feed.example.com/products.xml answered 503.","running":false,"stoppable":true,"class":"Alloy.Jobs.ProductImportJob","source":"Jobs/ProductImportJob.cs:14"}
```

Narrow the list:

```bash
opticli jobs --failed      # the last run failed, couldn't start or was aborted
opticli jobs --enabled     # or --disabled
opticli jobs --all         # also the jobs the CMS hides from the admin UI
```

A job in your code that the database doesn't have yet is listed with `registered: false`: the site registers jobs when
it starts. A job of the site's own assemblies whose class is gone has `inCode: false`; the CMS keeps its row.

### 2. Read the job's log

```bash
opticli jobs log "Publish Delayed Content Versions" --limit 3
```

```json
{"job":"Publish Delayed Content Versions","jobId":"17f4a400-75e5-4449-a0ae-c44bfa50a213","started":"2026-10-21T09:17:52.061Z","finished":"2026-10-21T09:17:52.103Z","duration":"0.0 s","durationMs":42,"status":"succeeded","trigger":"user","server":"nova","message":"Nothing was published."}
{"job":"Publish Delayed Content Versions","jobId":"17f4a400-75e5-4449-a0ae-c44bfa50a213","started":"2026-10-21T09:04:07.143Z","finished":"2026-10-21T09:04:07.217Z","duration":"0.1 s","durationMs":73,"status":"succeeded","trigger":"user","server":"nova","message":"Nothing was published."}
```

(Trimmed.) Each run, latest first, says when it `started` and `finished`, how long it took, its `status`, what
started it (`trigger`: `scheduler`, `user` for the admin UI or `jobs run`, `restart` after its process died), the
`server` that ran it, and the job's `message` in full (it can be HTML). On a restored copy of production, `server`
names production's machine, and the latest run is the last one before the backup.

For the nightly import, a run that failed reads like this:

```json
{"job":"Product import","jobId":"...","started":"2026-12-10T02:00:03.1Z","finished":"2026-12-10T02:04:31.2Z","duration":"4 min 28 s","durationMs":268100,"status":"failed","trigger":"scheduler","server":"WEB01","message":"The product feed at https://feed.example.com/products.xml answered 503."}
```

To see what failed across all jobs since yesterday:

```bash
opticli jobs log --failed --since 1d
```

`jobs log` shows 20 runs at a time (`--limit`, and `meta.next` as `--cursor` for more); the CMS keeps the latest 1000
runs of each job. A job is named by its name, its id, its class (`ProductImportJob` or the full name) or a part of its
name only it has, so `opticli jobs log import` works when one job has "import" in its name.

Or ask your coding agent:

```prompt
Did the Product import job run last night, and how did it end? If it failed, show me the message and find the code
in the job that produces it.
```

The skill tells it to start with `jobs log` and `jobs`, and never to run, stop or reschedule a job unless you ask.

### 3. Know why nothing runs on its own locally

`opticli serve` turns the site's scheduler off for its run. A restored copy of production has its jobs enabled with
next runs in the past, and a site started against it would start every overdue job at once: imports and syncs reach
external systems, emails go out, and Automatic Emptying of Trash deletes the recycle bin for good.

```bash
opticli serve
opticli serve --status
```

`serve --status` and `doctor` say `scheduler: off`, `doctor` counts the overdue jobs, and the site's log
(`opticli serve --logs`) has `[opticli] Scheduler is off for this run`. The site still registers its jobs, and
`jobs run` still runs one. So locally, a job that didn't run on its schedule is expected: nothing starts it but you.

`serve --scheduler` leaves the scheduler as the site sets it, and warns about the overdue jobs. Don't use it on a
restored copy. A site you start yourself (from your IDE, with `dotnet run`, `opticli env` or IDE mode) runs the
scheduler as the site sets it; disable the jobs you don't want first (step 6).

### 4. Run the job

```bash
opticli jobs run "Product import" --dry-run
opticli jobs run "Product import"
```

The dry run checks that the job exists, isn't running and isn't refused, without starting it. Then `jobs run` starts
it through the site, as the admin UI's "Start manually" does, also while the scheduler is off. It runs as the user
`opticli`. On a terminal, the job's status messages show as it goes (`[Product import] ...`), and the command waits
and ends with the run:

```bash
opticli jobs run "Publish Delayed Content Versions"
```

```json
{"job":"Publish Delayed Content Versions","id":"17f4a400-75e5-4449-a0ae-c44bfa50a213","started":true,...,"status":"succeeded","duration":"0.0 s",...,"message":"Nothing was published."}
```

(Trimmed.) The exit code says how it ended, for a script or a CI step:

| Exit | Code | The run |
|---|---|---|
| 0 | | succeeded |
| 7 | `job_failed` | failed, couldn't start, or was stopped or aborted; `error.details` has its `status` and `message` |
| 4 | `timeout` | `--timeout <seconds>` ran out; the job goes on running |
| 5 | `conflict` | the job is running already |
| 130 | `cancelled` | you pressed Ctrl+C; the job goes on running |

A failed import ends like this:

```json
{"ok":false,"error":{"code":"job_failed","message":"'Product import' failed: The product feed at https://feed.example.com/products.xml answered 503.","hint":"details.message has the job's message; `opticli jobs log \"Product import\"` shows its earlier runs, and `opticli serve --logs` the site's log.","details":{"job":"Product import",...,"status":"failed",...,"warnings":["runs code opticli doesn't know: it may change content or contact external systems"]}},...}
```

(Trimmed.) A job that isn't the CMS's own (the site's, or an add-on's) runs without asking, with that warning: opticli
doesn't know what it changes or contacts. A successful run has it in `meta.warnings`. Run your import only against
the systems you mean it to reach.

`--no-wait` returns once the job has started. A run of an overdue job moves its next run on, as in the admin UI.

### 5. Stop it

```bash
opticli jobs stop "Product import"
```

`jobs stop` asks the job to stop, as the admin UI's Stop does, and waits up to 30 seconds for the run to end, normally
as `cancelled`. The job's own code decides when it stops: if it hasn't ended within the wait, the output says
`stopped: false` with a warning, and `opticli jobs log "Product import"` shows when it ends. Only a job the site
`serve` runs can be stopped this way, and only a job whose class supports it (`stoppable: true`).

### 6. Change its schedule

```bash
opticli jobs set "Product import" --enabled false --dry-run
```

```json
{"before":{...,"name":"Product import",...,"enabled":true,"schedule":"every 1 day","every":"1d","nextRun":"2026-12-11T02:00:00Z",...},"after":{...,"enabled":false,...},"changes":["enabled: true → false"],"dryRun":true,"saved":false}
```

(Trimmed.) Run it again without `--dry-run` to save it. `jobs set` changes the schedule through the CMS, as the admin
UI's form does:

```bash
opticli jobs set "Product import" --every 1h --next now
opticli jobs set "Product import" --every manual
opticli jobs set "Product import" --next 2026-12-12T02:00Z
```

- `--every` takes `30m`, `1h`, `1d`, `1w`, `1mo` (months) or `1y`, or `manual`, which clears the next run. `M` is
  refused as ambiguous, and so is anything under a minute.
- `--next` takes `now` or a time, UTC unless it has an offset. A time that has passed makes the job overdue.
- A job without a next run needs `--next` with `--every`.

Schedules aren't versioned: the output's `before` is the only record of what it was, so keep it if you may want it
back. With the scheduler off, a new next run only takes effect where a scheduler runs; the output warns, and
`jobs run` is how to run it now.

### 7. Jobs that delete for good

Some of the CMS's own jobs delete data for good: Automatic Emptying of Trash, Remove Abandoned BLOBs, Trim Content
Versions, Remove Unrelated Content Assets, Change Log Auto Truncate, Notification Message Truncate and Monitored Tasks
Auto Truncate, on CMS 13 also Remove Unused Content Variations, and Commerce's Remove Expired Carts, Permanently Delete
Archived and Remove Expired Lowest Price. Archive Function moves every expired page to its archive page. `jobs run`
refuses each of them (`refused`, exit 3, saying what the job does) unless you pass `--allow-destructive`:

```bash
opticli jobs run "Automatic Emptying of Trash" --allow-destructive
```

`jobs set` needs it too for a change that lets the scheduler run one of them: enabling it with a next run, an earlier
next run or a shorter interval. Disabling one or making it manual never does. On a restored copy, the recycle bin,
old versions and the change log are often the only copy, so think twice; nothing implies the flag.

## On a shared database

Against a shared development database, `jobs run`, `jobs stop` and `jobs set` are refused (exit 3), with no override:
the deployed site's scheduler uses the same jobs, and a job writes to the content everyone shares. `serve --scheduler`
is a `usage` error there, and the scheduler stays off. `jobs` and `jobs log` work: run, stop or reschedule the job in
that environment's own admin UI.

## On CMS 13

The CMS 13 database has only a job's class name. `jobs` shows the name admin mode shows: for the CMS's own jobs from a
table built into opticli (the names CMS 12 stored), for the site's own from `[ScheduledJob(DisplayName = ...)]`, else
the class name. Either name works wherever you name a job. A site's own job on CMS 13 has `source` from its
`[ScheduledJob]` class, as one with `[ScheduledPlugIn]` does on CMS 12.

## If something goes wrong

| What you see | What to do |
|---|---|
| `unreachable` (exit 4) on `jobs run`, `stop` or `set` | These go through the site. Start it with `opticli serve`; `opticli serve --logs --tail 40` shows why it didn't start. |
| `not_found` (exit 2): "is in the code ... but not in the database yet" | The site registers jobs when it starts. Build and run `opticli serve` once. |
| `not_found` (exit 2): "No scheduled job is named ..." | Check the name with `opticli jobs --all`. |
| `usage` (exit 1): "matches 2 jobs" | Give the full name in quotes, the class or the id. |
| `refused` (exit 3), naming what the job deletes or moves | It is one of the jobs in step 7. Pass `--allow-destructive` only if you mean it. |
| `refused` (exit 3): "runs against a shared database" | Run, stop or reschedule the job in that environment's admin UI. |
| `conflict` (exit 5): "is running already" | Wait for it (`opticli jobs log "<job>"`), or stop it with `opticli jobs stop "<job>"`. If it runs in another process against the same database, stop it there. |
| `job_failed` (exit 7) | Read `error.details.message`, then `opticli serve --logs` for the site's log around the run. |
| `timeout` (exit 4) | The job goes on running. Check it later with `opticli jobs log "<job>"`, or stop it. |
| `running: "stale"` in `jobs` | The process that ran it stopped without finishing. `jobs run` runs it again, with a warning. |
| `refused` (exit 3) on `jobs stop`: "can't be stopped" | Its class doesn't support stopping. Wait for it, or stop the site (`opticli serve --stop`), which aborts it. |
| Jobs start on their own under `serve` | `serve --status` says `scheduler: on`: the site's own code turns the scheduler on, and that wins. Disable the jobs you don't want with `jobs set --enabled false`. |

## Related

- [Scheduled jobs](https://github.com/Epinova/opticli/blob/main/docs/reference/cli/commands.md#scheduled-jobs) in the
  reference: every command, option and rule.
- [Scheduled jobs on CMS 13](https://github.com/Epinova/opticli/blob/main/docs/reference/cli/cms13.md#scheduled-jobs-on-cms-13)
- [Output and exit codes](https://github.com/Epinova/opticli/blob/main/docs/reference/cli/output.md#output-and-exit-codes)
- [Shared databases](https://github.com/Epinova/opticli/blob/main/docs/reference/cli/safety.md#shared-databases)
- [Work on a restored production database](restored-production-database.md), which keeps a restored copy's jobs from
  running.
- [Find and fix broken links](find-and-fix-broken-links.md), which runs the Link Validation job.
- [Find out what was deleted and bring it back](bring-back-deleted-content.md), before Automatic Emptying of Trash
  removes it.

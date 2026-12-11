---
title: Get started with opticli on your site
summary: Install opticli, check that it finds your site and its database, read a first page, teach your coding agent to use it, and save a first draft through the CMS.
audience: developers
group: Start here
order: 0
written-for: 0.40.4
---

Start here if you have heard of opticli and want to try it on a site you develop. In about ten minutes, opticli finds
your site and its database, you read a page and see the C# class behind it, your coding agent learns the commands, and
you save a draft through the CMS, look at it and throw it away again. Nothing in this guide publishes anything or
changes a database other than your local one.

The examples use Optimizely's Alloy sample site. On your own site, use one of your own pages instead of Alloy Track.

> **Note:** This guide is for developers using the CLI. Editors who want to use their AI assistant on the CMS start
> with [Connect your assistant to the CMS](../editors/connect-your-assistant.md); to add that to a site, see
> [Install the MCP module in your site](../mcp/install-the-module.md). For Playwright tests, see
> [Seed CMS content for Playwright tests](../tests/playwright-seed-content.md).

## Before you start

- The .NET 8 SDK or newer.
- An Optimizely CMS 12 or 13 site whose repository you have checked out.
- Its database on SQL Server: the one the site uses when you run it locally. A local SQL Server, a container, LocalDB
  on Windows or a remote development database such as Azure SQL all work.
- For step 5: the site builds and starts on your machine in `Development`. A CMS 12 site must run on .NET 8 or newer
  for that; reads work on any CMS 12 or 13 site.
- For step 4: a coding agent such as Claude Code. You can skip that step and use opticli on your own.

## Steps

### 1. Install opticli

opticli is a .NET global tool on NuGet:

```bash
dotnet tool install -g OptiCli
opticli --version
```

To update it later, run `dotnet tool update -g OptiCli`.

### 2. Check what opticli finds

Go to the site's repository (anywhere inside it works) and run `doctor`:

```bash
cd ~/src/alloy
opticli doctor
```

```text
healthy: yes
project:
  found:           yes
  path:            ~/src/alloy/Alloy.csproj
  howFound:        nearest CMS project above the working directory (~/src/alloy)
  cmsVersion:      12.21.2
connection:
  name:            EPiServerDB
  chosen:
    source:   appSettingsDevelopment
    location: appsettings.Development.json
    server:   localhost,1433
    database: alloy-demo
    local:    yes
database:
  reachable:        yes
  contentTypes:     24
  contentItems:     161
agent:
  state:     stopped
  message:   No opticli agent is running for this project.
```

This is shortened; `doctor` says more. Check three things:

- **project:** the web project opticli picked. It walks up from where you are to the solution and takes the project
  that references the CMS.
- **connection:** the connection string it uses and where it found it. It reads the site's `Development` configuration
  in ASP.NET Core's order: launch profiles, exported variables, user secrets, `appsettings.Development.json`,
  `appsettings.json`. A local database is used without asking. When the connection string points at a remote server,
  or the sources disagree, opticli asks you once which one is your development database and remembers it.
- **database:** whether it answers, and how much content it holds.

`agent: stopped` is expected. Reads go straight to the database, so the site doesn't need to be running for steps 3
and 4.

If `healthy` says `no`, the lines under it say why, and [If something goes wrong](#if-something-goes-wrong) below covers
the usual causes.

### 3. Read a first page

See which page types the site has and how many pages use each:

```bash
opticli types --kind page
```

```text
name           kind  instances  guid
-------------  ----  ---------  ------------------------------------
ArticlePage    page  5          aeecadf2-3e89-4117-adeb-f8d43565d2f4
ProductPage    page  3          17583dcd-3c11-49dd-a66d-0def0dd601fc
StandardPage   page  12         9ccc8a41-5c8c-4be0-8e73-520ff3de8267
StartPage      page  1          19671657-b684-4d95-a61f-8dd4fe60d559
...
```

Find the content behind a URL. A full URL works when the database has its host; a bare path uses the site with the
`*` host:

```bash
opticli resolve /en/alloy-track/
```

```text
ref:            7
type:           ProductPage
name:           Alloy Track
language:       en
status:         published
url:            /en/alloy-track/
site:           Alloy
```

`ref` is what every other command takes. Read two of its properties:

```bash
opticli get 7 --fields TeaserText,MetaTitle
```

```text
ref:            7
type:           ProductPage
name:           Alloy Track
status:         published
version:        7_1749
...
properties:
  MetaTitle:
    type:    LongString
    value:   Alloy Track, online risk management where the whole team gets involved in the project plan
    culture: en
  TeaserText:
    type:    LongString
    value:   Involve the whole team!
    culture: en
```

Leave out `--fields` to get every property, with ContentAreas, links and rich text decoded. To go from the content to
the code, `opticli type ProductPage` lists the type's properties with the file and line that declare each one, and the
C# class and Razor views it found in your source tree:

```text
properties:
  name        type        cultureSpecific  required  tab          order  source                           declaredIn
  ----------  ----------  ---------------  --------  -----------  -----  -------------------------------  ------------
  MetaTitle   LongString  yes              no        Metadata     100    Models/Pages/SitePageData.cs:17  SitePageData
  TeaserText  LongString  yes              no        Information  200    Models/Pages/SitePageData.cs:62  SitePageData
  ...
classes:
  file                         line  matchedBy  baseTypes
  ---------------------------  ----  ---------  --------------------------------
  Models/Pages/ProductPage.cs  16    guid       StandardPage, IHasRelatedContent
```

On a terminal opticli prints tables like these. When its output goes to a pipe or a coding agent, every command prints
one line of JSON instead, with the same fields:

```json
{"ok":true,"data":{"ref":"7","type":"ProductPage","name":"Alloy Track","status":"published",
 "url":"/en/alloy-track/","site":"Alloy",
 "properties":{"TeaserText":{"type":"LongString","value":"Involve the whole team!","culture":"en"}}},
 "meta":{"source":"db","version":"0.40.4"}}
```

### 4. Teach your coding agent

opticli comes with a skill for Claude Code: what opticli is for, when to use it and how to use it safely. Install it
for yourself, or into the repository to share it with your team through git:

```bash
opticli skill install          # into ~/.claude/skills/opticli/
opticli skill install --repo   # into the repository's .claude/skills/opticli/
```

```text
status:    installed
version:   0.40.4
files:     reference.md, SKILL.md
```

For another agent, add the skill to its instruction file instead: `opticli skill print >> AGENTS.md`. Then ask your
agent a question about the site's content as you would ask a colleague:

```prompt
What does the Alloy Track page show in its content areas, and which C# class defines its page type?
```

The agent runs `resolve`, `get` and `type` itself and answers with names next to refs. The skill tells it to only
read unless you ask for a change, to dry-run every change first, and never to publish or delete unless you ask. After
updating opticli, run `opticli skill install` again: `doctor` warns when the installed skill is older than opticli.

### 5. Save a first draft

Changes go through the CMS's own API inside the running site, so they are validated, versioned and saved as drafts,
as when an editor saves in the edit UI. `opticli serve` starts the site's existing build output with a small site
agent loaded into it. It doesn't change your code or files. Build the site first if you haven't (`opticli serve
--build` does that for you):

```bash
opticli serve
```

```text
state:        running
message:      Agent running at http://127.0.0.1:5201/.
mode:         background
agent:
  version:     0.40.4
  cmsVersion:  12.21.2
  environment: Development
  principal:   opticli
database:
  name:           alloy-demo
  local:          yes
  pinned:         yes
scheduler:    off
```

The site starts in the background, which takes 30 to 60 seconds. It runs against the database `doctor` showed
(`pinned`), and the site's scheduled jobs stay off while it runs.

> **Note:** If you already have the site running from your IDE, `serve` starts a second copy. The one in your IDE keeps
> its own content cache, so it shows what opticli saved only after you restart it. `opticli ide on` makes the site you
> start from Rider, Visual Studio or `dotnet run` load the site agent itself, so changes go through that site and show
> there at once: see
> [IDE mode](https://github.com/Epinova/opticli/blob/main/docs/reference/cli/serve.md#running-the-site-from-your-ide-ide-mode).
> For this guide, `serve` is simpler: it starts and stops without changing anything in the project.

Try the change as a dry run first. Nothing is saved:

```bash
opticli set 7 TeaserText="Plan, track and report with the whole team" --dry-run
```

```text
saved:        no
published:    no
dryRun:       yes
valid:        yes
changes:
  property    before                   after
  ----------  -----------------------  ------------------------------------------
  TeaserText  Involve the whole team!  Plan, track and report with the whole team
```

`valid: yes` means the CMS accepted the value. Now save it:

```bash
opticli set 7 TeaserText="Plan, track and report with the whole team"
```

```text
ref:          7
version:      7_2754
status:       checkedOut
saved:        yes
published:    no
```

The page has a new draft, version `7_2754`; the published page is unchanged. `opticli get 7 --version latest --fields
TeaserText` reads the draft back, and in the edit UI the draft shows as saved by `opticli`. To sign in to the edit UI
on a database where you have no login, `opticli users add` makes one: see
[Get a local login](restored-production-database.md#5-get-a-local-login).

### 6. Throw the draft away and stop the site

This was a test, so discard the draft. `discard` deletes one unpublished version and can't be undone:

```bash
opticli discard 7_2754
opticli serve --stop
```

The page is back as it was. When you do want a change live, `opticli publish` publishes it, or leave the draft for an
editor to review and publish in the CMS.

## Where to go next

- [Find content and the code behind it](find-content-and-code.md): from a URL or a name to the content, its class, its
  views and every page that uses it.
- [Work on a restored production database](restored-production-database.md): sites on localhost, a local login and
  scheduled jobs kept quiet.
- [Pull content from staging into your local database](pull-from-staging.md): keep your local database current without
  another restore.
- [Take content changes to production](take-changes-to-production.md): your agent prepares and seals the change, and
  you run it in your own terminal.
- [Hand a batch of changes to editors as a project](hand-changes-to-editors-as-a-project.md): let an editor review
  your agent's drafts together and publish them in one go.
- [Seed CMS content for Playwright tests](../tests/playwright-seed-content.md) and
  [Build a test database from scratch](../tests/build-a-test-database.md): content for end-to-end tests, made by code.
- [Reads, writes and the site agent](../how-it-works/reads-and-writes.md): why reads need nothing running and writes
  need `serve`.

## If something goes wrong

| What you see | What to do |
|---|---|
| `not_found` (exit 2): "No Optimizely CMS 12 or 13 project … found" | Run opticli from inside the site's repository, or pass `--project <path to the site's .csproj>`. |
| `not_found` (exit 2): "No connection string 'EPiServerDB' found" | The site names its connection string differently: pass `--connection-name <name>`. Or it keeps it somewhere opticli doesn't read, such as Key Vault: put the development one in user secrets. |
| `needs_selection` (exit 6) | opticli doesn't know which database is your development database yet. On a terminal it shows a list; otherwise run `opticli db list` and `opticli db use <id>`. |
| `doctor` shows the wrong database | A launch profile in `Properties/launchSettings.json` wins over user secrets. Fix the source, or choose with `opticli db use <id>`. |
| `refused` (exit 3) on a LocalDB connection string | Linux and macOS have no LocalDB. Point the connection string at a SQL Server database by name, such as SQL Server in a container. |
| `login_failed` (exit 4) | The server answered but refused the login: the identity has no user in the database, the password is wrong, or the database doesn't exist. For Microsoft Entra ID, sign in with `az login` first. `error.details.identity` names who opticli signed in as. |
| `serve` warns that the sources are newer than the build | Run `opticli serve --build`, or build the site yourself, and start it again. |
| The site doesn't start | `opticli serve --logs` shows the site's own log. It starts in `Development` with the site's own configuration, so it needs whatever the site needs to start on your machine. |
| `serve` refuses a remote database | `serve` runs the site against a local database or the one you chose as your development database. See [Which database](https://github.com/Epinova/opticli/blob/main/docs/reference/cli/databases.md#which-database). |

## Related

- [Which database](https://github.com/Epinova/opticli/blob/main/docs/reference/cli/databases.md#which-database)
- [serve and env](https://github.com/Epinova/opticli/blob/main/docs/reference/cli/serve.md)
- [Safety model](https://github.com/Epinova/opticli/blob/main/docs/reference/cli/safety.md)
- [Commands](https://github.com/Epinova/opticli/blob/main/docs/reference/cli/commands.md)
- [Output and exit codes](https://github.com/Epinova/opticli/blob/main/docs/reference/cli/output.md#output-and-exit-codes)

---
title: Databases, environments and roles
summary: Which database opticli works on, how it tells production from the rest, and how content moves between them.
audience: how-it-works
order: 2
written-for: 0.40.4
---

A site has several databases: yours, perhaps a shared development one, test, staging and production. opticli treats
them very differently, and for good reason: a mistake in your local database costs you a restore, and a mistake in
production costs your editors their work.

## The development database

opticli works on the project's **development database**: the one the site uses when you run it locally in
`Development`. It reads the connection string from the site's own Development configuration. When that is a database
on your machine, opticli uses it without asking. When it points at a remote server, or the site's configuration sources
disagree, opticli asks you once to choose (`opticli db use`) and remembers it.

That choice is deliberately yours. A coding agent is told never to make it for you, and opticli never treats a remote
database as local: only loopback names and LocalDB count as local. A host name that happens to resolve to 127.0.0.1
counts as remote.

## Roles

Other environments' databases can be added by name, with a **role**: `local`, `dev`, `test` or `prod`. The role is
what decides what opticli may do there.

| Role | What opticli does there |
|---|---|
| `local` | Everything: reads, writes, `serve`, and `sync pull` into it. Only one database on your machine is `local`. |
| `dev`, `test`, a remote database without a role | Reads, and writes when you chose it as the development database, in *shared mode* (see below). Never `sync pull` into it. |
| `prod` | Reads only, when a run names it. Never the development database, never `serve`, never a write, except a sealed plan you run yourself. |

A role belongs to the **server and database**, not to the name you gave it. Once a database is `prod`, every entry,
setting and connection string that points at it is production, in every project. Making a role weaker (`prod` to
`test`) needs a person at a terminal who types the database's name, so an agent can't make production writable.

Save only a read-only login for production. opticli keeps connection strings in your user config, and `doctor` warns
when a production login could write.

## Shared mode

A remote development or test database is usually shared: with other developers, and with the environment it belongs
to. Against such a database the site runs in shared mode: the scheduler stays off, the CMS doesn't update the schema
or sync content types, and writes stop while your build and the database disagree. Commands that change what every
user of that database sees, such as site definitions and languages, are refused. Why that matters is the subject of
[Shared databases and drift](shared-databases-and-drift.md).

## How content moves between environments

Content flows in one direction freely and in the other only through a person.

```text
production ──export / sync pull (reads only)──▶ your local database
your local database ──sync push / apply --seal-for (a sealed plan)──▶ you run it at your terminal ──▶ production
```

- **Down** is easy, because it only reads the source. `export` writes content of any database as a plan folder.
  `sync pull` compares another environment's content with your local database by GUID and applies only what changed,
  through your local site. Production is fine as a source: it is read over SQL with read-only intent.
- **Up** is a plan that a coding agent may prepare and check, but only you may run. Sealing checks the plan against
  your local site and against production's content model, and records the plan and the state of
  every item it touches, so the run can tell when either changed. You then run it in
  your own terminal, typing the database's name and a write login that is never saved. A sealed plan creates, changes,
  moves, translates, publishes and restores; it never deletes, unpublishes or changes access rights.

What never travels this way: access rights, version history, Forms submissions, visitor groups, categories, users and
the schema. A database backup (or a bacpac) is still the tool for a whole database; `sync pull` keeps a restored copy
current afterwards.

## Why it is built like this

The rules aren't there because opticli expects you to make mistakes. They are there because a coding agent runs
commands without a person reading each one, and because the same connection string can end up in more places than
you remember. So the decisions that are hard to undo, which database counts as yours and anything that writes to
production, need a person at a terminal, and everything else can be automated safely.

opticli can't see everything: a tunnel on `localhost`, a hosts-file entry or a SQL alias that points a loopback name
at another server looks local to it. The reference lists those cases.

## Related

- [Work on a restored production database](../developers/restored-production-database.md)
- [Pull content from staging into your local database](../developers/pull-from-staging.md)
- [Take content changes to production](../developers/take-changes-to-production.md)
- Reference: [Databases and environments](https://github.com/Epinova/opticli/blob/main/docs/reference/cli/databases.md#databases-and-environments)
  and the [Safety model](https://github.com/Epinova/opticli/blob/main/docs/reference/cli/safety.md#safety-model), with
  what its rules can't see.

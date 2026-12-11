---
title: Shared databases and drift
summary: Why writes stop when your build and a shared database disagree, and what the differences tell you.
audience: how-it-works
order: 3
written-for: 0.40.4
---

Many teams develop against a shared database: an Azure SQL database that every developer's site points at, often the
same one a development or test environment runs on. opticli works with one, but more carefully than with a database of
your own. This page explains why.

## The database doesn't know which code runs against it

A CMS database holds content, and the content model it was last saved with: content types, properties, Dynamic Data
Store types, EF Core migrations, the CMS's schema version. It doesn't record which build or commit wrote it. Your local
build has its own idea of the model: the classes on your branch.

On your own database those are the same thing, because your site updates the database when it starts. On a shared
database they often aren't. A colleague has deployed a branch with a new property, or you have one they don't, or a
class was removed from code and the CMS kept its type for the content that uses it.

A write runs your build's code: its models, but also its event handlers, its validation and anything else that reacts
to a save. If that build doesn't match the database, the save can be wrong in ways nobody notices until later, for
everyone who uses that database.

## Drift

So before writing to a shared database, opticli compares the two. Each difference is **drift**:

- content types and properties in the code but not in the database, and the other way round;
- a property's type or culture-specific setting, and renames not applied yet;
- EF Core migrations, Dynamic Data Store types and the CMS schema version.

Each difference says which side is ahead:

| `ahead` | What it usually means | What to do |
|---|---|---|
| `local` | Your branch has changes that aren't deployed there. | Check out what is deployed, or deploy first. |
| `database` | The environment runs newer code than your checkout, or code was removed and the CMS kept its type or property. | Pull and build; for removed code, see below. |
| `unknown` | They differ, and the database doesn't say which side changed. | Look at the item. |

For a type or property that is only in the database, opticli looks through your checkout's git history for the commit
that removed it, and names it. That turns "the database has something your build lacks" into "this class was removed
from code in abc1234 on 14 September", which is usually the whole answer.

Some differences don't count. Display names, sort order, tabs, required and `[AllowedTypes]` aren't stored with the
model; the running code decides them, so they never show as drift.

## What stops

While there is any drift, **every write stops**, not only writes to a type that differs, because the risk is the build
as a whole. On a terminal opticli shows the differences and asks. Elsewhere, such as for a coding agent, the write
fails with `drift` (exit 5) and a fingerprint; `--accept-drift <fingerprint>` confirms. The fingerprint stops counting
as soon as the differences change, so an old confirmation can't approve a new difference.

Reads keep working, because they don't run the site's code. Dry runs don't stop either.

## What opticli can't turn off

Shared mode turns off what it can: the scheduler, automatic schema updates, content type sync. It can't turn off your
site's own startup code. Against a shared database a local build still runs `Database.Migrate()` if the site calls it
at startup, registers its scheduled jobs, creates add-ons' content roots and runs initialization modules that write.

That is why the reference recommends a SQL login without DDL rights for a shared database where you can: a schema
change then fails instead of reaching everyone.

## Related

- [Databases, environments and roles](databases-and-roles.md): what makes a database shared.
- [Tidy up what editors are offered](../developers/tidy-content-types.md): what content types editors see, and those
  that removed code left in the database.
- Reference: [Shared databases](https://github.com/Epinova/opticli/blob/main/docs/reference/cli/safety.md#shared-databases),
  with every check and how the git lookup works.

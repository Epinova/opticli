---
title: Plans and dry runs
summary: Why every change can be checked before it happens, and why a batch of changes is a plan file.
audience: how-it-works
order: 4
written-for: 0.40.4
---

A coding agent that changes content needs two things a person in the edit UI gets for free: a way to see what will
happen before it happens, and a way to do a batch of changes as one piece of work that can be read, checked and run
again. In opticli those are the dry run and the plan.

## Dry runs

Every write command takes `--dry-run`. A dry run goes all the way through the site, as the write would: the CMS loads
the content, applies the change in memory, validates it, checks where it may go and which types are allowed there,
and then doesn't save. What comes back is the content before and after.

So a dry run catches almost everything a real write would: a value the property can't take, a block type the
ContentArea doesn't allow, a parent that doesn't allow the type, a newer version someone saved meanwhile. What it
can't catch is what the site's own code does when content is saved, since that runs only on a real save. That is why
a real write reports `siteChanges`: what the site's event handlers did besides the write itself.

The habit opticli teaches agents is simple: dry-run first, then write, then read the result back.

## Plans

A **plan** is a JSON file of steps (`create`, `set`, `area`, `translate`, `publish`, `upload`, and more) that
`opticli apply` runs in order. It is how opticli does anything bigger than one change:

- **Steps refer to each other.** A step can name what an earlier step created as `$id`: create a page, create a block
  in its folder, add the block to the page's ContentArea. Nothing needs the database ids in advance.
- **The whole plan is checked first.** `apply --dry-run` checks every step against the site before anything is saved.
- **It is a file.** A plan can be read by a person, reviewed in a pull request, kept in the repository next to the
  site, and run again on another database.

### Same GUIDs everywhere, safe to run again

A plan with a `guidNamespace` gives what it creates the same GUIDs in every database. With `--update-existing`,
running it again updates what is already there instead of making copies, and steps that are already done change
nothing. That makes a plan a description of the content you want, not a script of what to do once. It is what makes
plans useful for:

- seeding test content that every run of a test suite puts back the same way;
- building a test database from nothing, languages and sites included;
- bringing content from one database into another: `export` writes a plan, `apply --update-existing` reads it.

### One draft per content, as an editor would

A plan saves one draft per content item and language, as the edit UI does: a second change to the same page saves into
the draft the first one made. Discarding that draft undoes all of the plan's changes to it at once.

### When a plan stops halfway

A plan isn't a database transaction: each step is a save through the CMS. When a step fails, or you press Ctrl+C, the
plan stops there. The result says what was saved, with an undo hint for each step, and marks itself `partial`, so you
can see what to put back or run the rest again.

## Seals: a plan for production

The same plan format carries content to production. There, opticli adds a **seal**: a record of the plan, the build
and production's state when the plan was checked. Only a person runs a sealed plan, in their own terminal, and it runs
only if nothing it was checked against has changed. See
[Databases, environments and roles](databases-and-roles.md#how-content-moves-between-environments).

## The MCP module works the same way

An editor's assistant works with dry runs too: the module's write tools take `dryRun`, and the assistant is told to
check a change and show it to the editor before saving it. A site's own write tools return a plan, which the module checks with a dry run and
runs only with a token from that dry run. See [How the MCP module works](the-mcp-module.md).

## Related

- [Hand a batch of changes to editors as a project](../developers/hand-changes-to-editors-as-a-project.md): a plan
  whose drafts go into a CMS project.
- [Seed CMS content for Playwright tests](../tests/playwright-seed-content.md) and
  [Build a test database from scratch](../tests/build-a-test-database.md): plans run again and again.
- Reference: [Commands: Writing](https://github.com/Epinova/opticli/blob/main/docs/reference/cli/commands.md#writing-needs-opticli-serve)
  and [the plan format](https://github.com/Epinova/opticli/blob/main/skill/reference.md#plans-apply).

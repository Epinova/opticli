---
title: Drafts, publishing and other people's changes
summary: Why changes are drafts by default, and why a publish stops when it would take a colleague's work live.
audience: how-it-works
order: 5
written-for: 0.40.4
---

Optimizely keeps every save as a version, and only one version of each language is published. That gives opticli, and
an editor's assistant, a safe default and one hard problem. The default is drafts. The problem is that a publish puts a
whole version live, including changes somebody else made.

## Drafts by default

A write saves a draft, which visitors don't see, unless you ask for it to be published (`--publish`, `publish`, or
asking the assistant to publish). A draft can be looked at in the edit UI, compared with the published version, changed
by an editor, published, or thrown away. Nothing is lost by saving one.

That is why the CLI only publishes when told to, why a coding agent is told never to publish unless you asked, and why
the MCP module's publishing is off until the site turns it on (`AllowPublish`) and the editor allows it when they
connect.

## A publish takes the whole version live

The CMS doesn't publish a change. It publishes a version, and a version holds everything saved in it. Say a
colleague saved a new introduction on the About us page this morning and hasn't published it yet. If you now change the
heading of the latest version and publish, their introduction goes live too, before they meant it to.

So before a publish, opticli and the MCP module check who else has unpublished changes in that version:

- On a terminal, opticli shows who saved what, and asks.
- Elsewhere (a coding agent, a script) the publish fails with a `conflict` that lists them. `--include-draft` confirms
  it, after you have decided. `--from published` instead bases your change on the published version and leaves
  theirs out as a draft of its own.
- An editor's assistant gets the same `conflict`, and is told to ask the editor before it confirms with
  `includeDraft`.

The check works the other way round too. Publishing an older version that someone else published over since would
replace their published work. That is a `conflict` with `newerPublished` for an assistant until the editor confirms it,
and a warning that names whose version was replaced on the CLI.

`includeDraft` is a confirmation, not a permission. What may be published is still decided by the editor's access
rights and the site's settings.

## Blocks have drafts of their own

Where the site's edit UI makes new blocks in a ContentArea as shared blocks in the page's "For this page" folder, each
block is content with versions of its own. A publish of the page doesn't take a colleague's draft of such a block live
along with it: the block stays a draft unless the publish names it. Inline blocks, stored in the page itself, are part
of the page's version and publish with it.

## Approval sequences and projects

Two CMS features change how publishing works, and both are respected:

- **Approval sequences.** Content under one isn't published directly. It is sent for review instead, as the edit UI's
  Ready for Review does (`--request-approval`, or the assistant's `requestApproval`).
- **Projects.** A CMS project collects drafts of several items so they can be reviewed and published together.
  Publishing a project publishes only the items marked Ready to publish, and stops with nothing published if any of
  them has a problem.

## Who saved it

A save from the CLI is attributed to the user `opticli`, so an editor can see in the version list which versions an
agent made. A save from an editor's assistant is attributed to the editor, because the assistant works as them, with
their access rights.

## Related

- [When someone else has changes on the page](../editors/someone-elses-draft.md): what the editor sees.
- [Collect changes in a project and publish them together](../editors/collect-changes-in-a-project.md) and
  [Hand a batch of changes to editors as a project](../developers/hand-changes-to-editors-as-a-project.md).
- Reference: [Commands: Writing](https://github.com/Epinova/opticli/blob/main/docs/reference/cli/commands.md#writing-needs-opticli-serve),
  [New blocks in a ContentArea](https://github.com/Epinova/opticli/blob/main/docs/reference/cli/content-areas.md#new-blocks-in-a-contentarea),
  [CMS projects](https://github.com/Epinova/opticli/blob/main/docs/reference/cli/cms-projects.md#cms-projects) and the
  MCP module's [security model](https://github.com/Epinova/opticli/blob/main/docs/reference/mcp/security.md#security-model).

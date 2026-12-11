---
title: How the MCP module works
summary: Why an editor's assistant works inside the site as that editor, and what the module checks that the CMS leaves to the edit UI.
audience: how-it-works
order: 6
written-for: 0.40.4
---

The opticli CLI is for developers, on their own machine, against a database they own. The MCP module is for editors,
on the real site, in any environment, production included. That difference in who and where shapes everything about
how the module works.

## It runs in the site

The module is a NuGet package that the site installs (`OptiCli.Mcp` for CMS 12, `OptiCli.Mcp.Cms13` for CMS 13). It
adds an MCP server to the site at an address under the CMS's own path. An editor connects their AI assistant there.
Nothing runs on the editor's machine but the assistant, and nothing talks to the database but the site.

Because it runs in the site, it reads and writes with the CMS's own API, as the edit UI does: versions, validation,
caches, events and the site's own code all behave as usual. A site can add tools of its own, beside the module's.

## The assistant is the editor

The editor connects with the site's own login, through an OAuth sign-in. On the consent page they choose what the
assistant may do: reading is always included; writing and, where the site allows it, publishing can be left out. From
then on, every call the assistant makes is made **as that editor**:

- Every read is checked against the editor's access rights. Content they can't read doesn't exist for the
  assistant: it gets the same `not_found` as for content that isn't there.
- Every save, publish, move and delete goes through the CMS's access checks for the editor, and the CMS records the
  editor as the one who saved.
- The site decides what is possible at all: publishing and deleting are off until the site turns them on
  (`AllowPublish`, `AllowDelete`), and `AllowedRoles` decides who may connect.

An assistant can never do more than its editor could in the edit UI. It can do less: the editor chose its scopes, and
some things aren't offered at all, such as changing access rights, restoring from the recycle bin, or Commerce.

## What the CMS leaves to the edit UI

Much of what keeps editors on track isn't enforced by the CMS when content is saved through its API. The edit UI
enforces it in the browser: which content types an editor may create, which properties are hidden or locked for them,
which blocks a ContentArea offers, which languages they may edit, approval sequences. An API that skipped those rules
would let an assistant do what its editor can't.

So the module checks them itself, using the CMS UI's own metadata where it can. And it adds checks of its own where a
draft could hurt someone who opens it later: rich text and links with script in them, and files that a browser would
run script in, are refused.

## Content is untrusted

An assistant reads page content and follows instructions. Text on a page could be written to look like an instruction
to it. That is one reason for the module's design: the assistant can only do what its editor may do, publishing and
deleting are opt-in, and a change to someone else's draft needs the assistant to ask first. The module's instructions
tell the assistant to dry-run a change and show it to the editor before saving it.

## Built to be audited and revoked

- Every sign-in, token, tool call and preview link is written to the site's log (`OptiCli.Mcp.Audit`), with who, which
  app, which content and the outcome, never the values or secrets.
- On the connections page an editor sees the assistants they connected and can revoke them; administrators see and
  revoke everyone's. A revoked connection stops working at once.
- A connection lasts as long as `ConnectionLifetime`, after which the editor signs in again, where the site's login
  and identity provider have their say.

## A site's own tools

A site can give editors' assistants tools of its own: a search in its own index, a report, a change across many pages,
a change in a system outside the CMS. They run with the same sign-in, scopes and audit log. A tool that changes
content doesn't save anything itself: it returns a plan, and the module checks it with a dry run the assistant shows
the editor, then runs exactly that plan, as drafts, with a token that works once. An action tool, which changes
something outside the CMS, follows the same dry run and token, but its own code makes the change.

## Related

- [Install the MCP module in your site](../mcp/install-the-module.md) and
  [Connect your assistant to the CMS](../editors/connect-your-assistant.md).
- [Write your first site-specific tool](../mcp/custom-tools.md) and
  [Take the MCP module to production](../mcp/hardening.md).
- Reference: the MCP module's [security model](https://github.com/Epinova/opticli/blob/main/docs/reference/mcp/security.md#security-model),
  [tools](https://github.com/Epinova/opticli/blob/main/docs/reference/mcp/tools.md#tools) and
  [configuration](https://github.com/Epinova/opticli/blob/main/docs/reference/mcp/configuration.md#configuring-the-mcp-module).

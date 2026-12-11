---
title: Add blocks to a page with your assistant
summary: Have your assistant put new blocks in a page's content area, know where the CMS keeps them, review them, and publish the page and its blocks together.
audience: editors
group: Work on content
order: 11
written-for: 0.40.4
---

A page's content area holds blocks: a text, a teaser, a call to action. Your assistant can add new ones, change them
and put them in order, as you would with **Create a new block** in the CMS. Where the new block ends up depends on how
your site is set up, and that matters when you publish. By the end of this guide your assistant has added blocks to a
page as a draft, you have reviewed them in the CMS, and the page has gone live with its blocks.

## Before you start

- Your assistant is connected to the site ([Connect your assistant to the CMS](connect-your-assistant.md)).
- You may create and edit content on the page in the CMS. The assistant can add a block only where **Create a new
  block** in the CMS would let you, and only of a type the CMS offers there.
- To publish through the assistant, the site must let assistants publish (it doesn't by default), and you must have
  allowed it on the consent page. Otherwise you publish in the CMS; step 5 says what to look out for.

## Steps

### 1. See what the page has

```prompt
Which blocks does the Alloy Plan page show in its main content area, in order?
```

The assistant lists the blocks with their names and types. Blocks that are content of their own have an id; blocks
stored in the page itself (inline blocks) have none. Both kinds can be on the same page.

### 2. Ask for the new blocks

Say what each block should contain and where it goes:

```prompt
Add a text block after the first block on the Alloy Plan page, named "Pricing intro", with a short paragraph saying
that every plan can be tried free for 30 days.
```

The assistant first shows you a dry run: the area as it will be, with the new block, its name and values. Nothing is
saved yet. A required field you didn't give, or a block type the area doesn't allow, shows up here, and the assistant
asks you for what is missing. When you agree, it saves the page as a draft.

### 3. Know where the new block is kept

Your site keeps a new block in one of two places, the same way **Create a new block** does in the CMS. The assistant
follows the site and can't choose the other:

- **In the page itself** (an inline block). It has no id of its own, and you find it only in the page's content area.
  It is saved and published with the page.
- **As a block of its own, in the page's "For this page" folder.** You see it in the assets pane when the page is
  open, under **For this page**. The assistant tells you its name and id, and that it was saved as a draft. It is
  published separately from the page (step 5). (**Create a new block** in the CMS publishes such a block at once when
  you may publish; the assistant saves it as a draft, so nothing goes live before you ask.)

Blocks the page had already stay as they are: an inline block stays inline when the assistant changes it.

### 4. Review the draft

The assistant gives you an edit link to the page's draft. Open it in the CMS and look at the content area, or open the
preview link to see the page as visitors will.

When the assistant changed a block of the page's folder that is already published, the preview still shows that
block's published version until the block is published too. The assistant tells you when that is the case, and when
you publish the page (step 5) it asks whether that change should go live with it.

To change a block later, name it:

```prompt
On the Alloy Plan page, change the "Pricing intro" block to say 14 days instead of 30.
```

A block of its own is changed as its own draft; an inline block through a new draft of the page.

If a colleague has an unpublished change to one of the page's own blocks, and the assistant would replace that block's
values (rewriting the whole content area, say), it stops and tells you whose change it is. It replaces their change
only if you say so; otherwise it leaves that block as it is, or changes the block on top of their draft.

### 5. Publish the page and its blocks

```prompt
Publish the Alloy Plan page.
```

Before it publishes, the assistant checks the publish without saving anything and tells you what goes live, and asks
you to confirm. When it publishes the page, it also publishes the blocks in the page's "For this page" folder that the
page shows **and that have never been published**: they can't show until they are. It lists them.

A block that is already live keeps its newer draft: someone may still be working on that change. The assistant names
such blocks before you confirm. If their changes should go live with the page, say so:

```prompt
Publish the Alloy Plan page, and the change to the "Pricing intro" block too.
```

You can also keep a new block back, so the page goes live without it:

```prompt
Publish the Alloy Plan page, but keep the "Spring offer" block as a draft.
```

When the page itself has nothing new to publish (it is live as it is), only the blocks you name go live, also a block
that was never published: a block kept back stays back until you ask for it by name.

A draft of such a block that someone else saved is left out, even a block that was never published: the assistant
tells you whose it is, and it goes live with the page only when you name that block. Agreeing that a colleague's change
to one block may be replaced doesn't put another colleague's draft of another block live (see
[When someone else has changes on the page](someone-elses-draft.md)). A block that needs a reviewer is left out too.

```prompt
Publish the Alloy Plan page, and the colleague's draft of the "Opening hours" block too.
```

> **Note:** Publishing the page in the CMS publishes the page alone. Blocks of the page's folder that are drafts stay
> drafts, and visitors don't see them. If you publish in the CMS, publish those blocks too: open each one from
> **For this page** in the assets pane and publish it, before or after the page.

Where the site doesn't let assistants publish, the assistant tells you which blocks to publish along with the page.

### 6. Pages with an approval sequence

A reviewer's approval publishes the page alone. So on a site that keeps new blocks in the page's folder, the
assistant can't send the page for review while it shows blocks that have never been published (a block that is live
already doesn't stop it: the page then shows that block as it is live). It tells you so, and offers two ways:

- **A project.** The assistant saves the page and its new blocks in a CMS project and sends them for review together;
  publishing the project puts them live together. See
  [Collect changes in a project and publish them together](collect-changes-in-a-project.md).

  ```prompt
  Put the new blocks on Alloy Plan in the "Pricing" project and send them for review with the page.
  ```

- **Blocks first.** Keep the page as a draft, publish the blocks (or send them for review: blocks in the folder of a
  page with an approval sequence usually need approval too), then send the page for review.

## If something goes wrong

- **"You don't have Create access to …" or "The CMS edit UI doesn't offer … for a new block".** You couldn't make that
  block in the CMS either. Ask your CMS administrator for access, or choose another block type.
- **"… would go for review while its ContentAreas show blocks of its "For this page" folder that aren't published".**
  See step 6.
- **"… is published already, so its newer draft stays a draft".** The block was live before, and the page went live
  showing it as it was. If its change should go live now, ask the assistant to publish the page again with that block
  (the page has nothing new, so only the block goes live), or to publish the block on its own.
- **"… No draft of a block … goes along either, so there is nothing to publish".** The page is live as it is, and you
  named no block. The assistant lists the blocks with unpublished changes it could publish; say which should go live.
- **"The write would save a new version of the block … over changes saved by …".** A colleague has an unpublished
  change to that block. Tell the assistant whether to replace it; see
  [When someone else has changes on the page](someone-elses-draft.md).
- **"… is a draft … saved, so it stays a draft".** A colleague saved that block's draft, so the page went live
  without it. If their change should go live, ask the assistant to publish the page with that block by name, or to
  publish the block on its own.
- **"… wasn't published along".** The page went live without that block's draft. The message says why:
  - the block needs a reviewer: send it for review on its own;
  - it has an error: fix it, then publish it on its own;
  - you may not publish that block: ask someone who may;
  - its reviewers rejected it: save a new draft of the block, then publish it on its own or with the page;
  - it is scheduled to be published on its own: the page shows its published version until then.
- **The published page shows a block's old text, or not the new block.** That block is still a draft, for instance
  because the page was published in the CMS. Ask the assistant to publish that block, or publish it in the CMS.

## Related

- [Connect your assistant to the CMS](connect-your-assistant.md)
- [When someone else has changes on the page](someone-elses-draft.md)
- [Collect changes in a project and publish them together](collect-changes-in-a-project.md)
- [Opticli for editors](https://epinova.github.io/opticli/editors/)
- [Build a new page with your assistant](build-a-new-page.md)
- Reference: [New blocks in a ContentArea](https://github.com/Epinova/opticli/blob/main/docs/reference/cli/content-areas.md#new-blocks-in-a-contentarea) and
  [Security model](https://github.com/Epinova/opticli/blob/main/docs/reference/mcp/security.md#security-model)

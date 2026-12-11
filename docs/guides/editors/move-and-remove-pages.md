---
title: Move, unpublish and remove pages with your assistant
summary: Reorganise a section with your assistant, moving pages to a new parent, taking one offline, putting one in the recycle bin and throwing away a draft, and know what your access rights and the site allow.
audience: editors
group: Work on content
order: 16
written-for: 0.40.4
---

Tidying up a section of the site usually means a few different things: some pages move to another parent, an old one
comes offline, one goes to the recycle bin, and a draft nobody needs is thrown away. Your assistant can do each of
these as you, with your access rights. By the end of this guide you have reorganised a section, and you know what the
assistant checks first, what it asks you, and what it won't do. The examples tidy up the Alloy site's "News" page.

## Before you start

- Your assistant is connected to the site ([Connect your assistant to the CMS](connect-your-assistant.md)), and you
  allowed it to create content and change drafts.
- Some of these tasks need more than changing drafts: the site has to allow them, and for publishing you must have
  allowed it on the consent page too. Publishing and deleting are both off unless your developer turned them on. Ask
  the assistant what it may do on this site, as in
  [Connect your assistant to the CMS](connect-your-assistant.md). Where the site doesn't allow something, the assistant
  tells you, and you do it in the CMS.

| Task | What the site must allow |
|---|---|
| Move a page that is published, or has pages below it | publishing, and you allowed it on the consent page |
| Move a page that has never been published and has nothing below it | nothing more |
| Unpublish a page | publishing, and you allowed it on the consent page |
| Move a page to the recycle bin | deleting |
| Throw away your own draft | nothing more |
| Throw away a draft someone else saved | deleting |
| Throw away a version scheduled to be published | publishing, and you allowed it on the consent page |

Your access rights in the CMS apply on top of this; each step below says which ones it needs.

## Steps

### 1. Look at the section first

```prompt
List the pages below News, with whether each is published, and which of them have pages below them or unpublished
drafts.
```

The assistant lists the pages below the parent, in the site's order, and can check each page's versions: which are
published, which are drafts, and who saved them. Do this before you change anything: moving or deleting a page takes
everything below it along.

### 2. Move pages to another parent

```prompt
Move "Alloy Meet launch" and "Alloy Plan 2.0" from News to the Archive page.
```

The assistant first checks each move without making it, and tells you the page, where it is now and where it would
go. It moves the pages only after you confirm, one at a time. The check covers:

- **where the page may go**: the new parent's page type must allow the page's type below it, as when you create a page
  there;
- **your access rights**: Delete access on the page you move, Create access on the new parent, and Publish access on
  the new parent when the page is published, as the CMS requires;
- **whether visitors would notice**: a page that is published, or has pages below it, changes its address and the
  addresses of everything below it when it moves, so the site must allow publishing (see Before you start);
- **approval sequences**: a page that may be live isn't moved to where another approval sequence applies. Move it in
  the CMS, where you see what that means.

The page moves with everything below it. The assistant's answer has its new public address. Links that other sites,
bookmarks or search engines have to the old address may stop working.

### 3. Take a page offline

```prompt
Unpublish the "Alloy Track beta" page.
```

The assistant first checks that the page can be taken offline, tells you what will happen, and asks you to confirm.
Then visitors no longer see the page. You need Publish access on the page, as for publishing it. Things to know:

- **One language at a time.** Unpublishing takes one language version offline, the main language unless you name
  another. Other languages of the page stay live until you ask for them too.
- **Pages below it aren't unpublished.** Only the page you named is taken offline.
- **Nothing is lost.** The page keeps all its versions, and the history shows that you took it offline, and when.
  Drafts on the page stay drafts.
- **To put it back**, the assistant's answer names the version that was live. Ask the assistant to publish that version
  again, or publish it in the CMS.
- **A page with an approval sequence** isn't taken offline directly, as that would skip its reviewers. The assistant
  can send a draft that stops publishing now for review instead, and the page goes offline when a reviewer approves it.

### 4. Move a page to the recycle bin

Check what is below the page first, since it all goes along:

```prompt
What is below the "Old offers" page? Then move it to the recycle bin.
```

Things to know before you confirm:

- **There is no dry run.** The assistant can't check this step without doing it, so it asks you first, and then does
  it. Make sure you named the right page.
- **Everything below the page goes along**, in every language.
- **It goes offline at once.** A published page in the recycle bin is no longer on the site. This needs no publishing
  rights: the site must allow deleting, and you need Delete access on the page.
- **Links aren't checked.** The assistant has no way to look up which other pages link to this one, and nothing stops
  the delete when some do. Check in the CMS first if it matters.
- **A colleague's unpublished drafts on the page go along** to the recycle bin with it.

**Getting it back.** The assistant can't bring anything back from the recycle bin. Restore it in the CMS: open the
recycle bin, find the page and restore it, where you see what comes back live. A developer can also restore it with
opticli.

### 5. Throw away a draft

```prompt
Throw away the newest draft of the Alloy Track page. Show me what would be lost first.
```

The assistant shows you what the draft changed compared with the version that stays (the published one, if there is
one), and asks you to confirm. A thrown-away draft is deleted for good: it isn't in the recycle bin, and nobody can get
it back.

- **Only drafts.** The published version and versions that were published before are never thrown away. To take a page
  offline, unpublish it (step 3).
- **Not a page's only version.** A page that has just one version, such as a new page that was never published, can't
  lose it this way. Move the page to the recycle bin instead (step 4).
- **Not a version in review.** A reviewer must approve or reject it in the CMS first.
- **Someone else's draft.** The assistant tells you who saved it and asks you before it throws it away. It can do that
  only where the site allows deleting. Talk to your colleague first; see
  [When someone else has changes on the page](someone-elses-draft.md).
- **A version scheduled to be published.** Throwing it away cancels that publish, so the site must allow publishing.
- **Delete access.** The CMS needs Delete access on the page to throw away a version, your own drafts included.

## What the assistant won't do

Whatever your access rights, the assistant refuses to:

- move, unpublish or delete the site's root, a start page, the top asset folders or the recycle bin, and it won't move
  or delete anything that contains one of them;
- bring content back from the recycle bin (restore it in the CMS);
- delete a page for good, or empty the recycle bin: the only thing it deletes for good is a draft you asked it to
  throw away;
- change access rights, or remove a language version from a page. Do those in the CMS.

Everything else goes through the CMS's own access checks, as you: if you couldn't do it in the CMS, the assistant can't
either.

## If something goes wrong

| What you see | What to do |
|---|---|
| "This site doesn't let assistants publish, unpublish or schedule publishing, or change what visitors see in other ways" | The site doesn't allow publishing, which moving a live page and unpublishing need. Make the change in the CMS. |
| "This connection wasn't granted content:publish" | You unticked publishing on the consent page. Connect the assistant again and allow it, or make the change in the CMS. |
| "Deleting is turned off on this site" or "This site doesn't let assistants delete content, or discard what someone else saved" | Move the page to the recycle bin, or throw away the colleague's draft, in the CMS. |
| "You don't have … access to …" or "The CMS refused this for your access rights" | You don't have the access this needs (see step 2, 4 or 5). Ask your CMS administrator, or someone who has the access. |
| "… is not allowed below …" | The new parent's page type doesn't allow that page below it. Choose another parent. |
| "… is a site root, start page, asset root or the recycle bin" or "… contains …, a site root, start page or asset root" | The assistant won't move or delete these. Check that you named the right page. |
| "… may be live, and another approval sequence applies below …" | Move the page in the CMS. |
| "… is in the recycle bin; moving it out would restore it" | Restore the page in the CMS's recycle bin. |
| "… is already in the recycle bin" | Nothing to do: it was deleted before. Restore it in the CMS if that was a mistake. |
| "… isn't published …, so there is nothing to take offline" or "… is already offline" | The page isn't live in that language. Check the language, or leave it. |
| "… has an approval sequence, so it isn't taken offline directly" | Ask the assistant to send a draft that stops publishing now for review instead (step 3). |
| "… is in review" | A reviewer has to approve or reject the version in the CMS first. |
| "… is the published version" or "… was published before" | Only drafts can be thrown away. To take the page offline, unpublish it. |
| "… is the only version" | Move the page to the recycle bin instead. |
| "… was saved by …, not …; discarding it deletes their changes for good" | The draft is a colleague's. Talk to them, then tell the assistant whether to throw it away. |

> **Note:** Before you confirm a move or a delete, ask the assistant to list what is below the page. Both take
> everything below it along.

## Related

- [Build a new page with your assistant](build-a-new-page.md)
- [When someone else has changes on the page](someone-elses-draft.md)
- [Connect your assistant to the CMS](connect-your-assistant.md)
- [Opticli for editors](https://epinova.github.io/opticli/editors/)
- Reference: [Arguments](https://github.com/Epinova/opticli/blob/main/docs/reference/mcp/tools.md#arguments) of the
  module's tools, [Security model](https://github.com/Epinova/opticli/blob/main/docs/reference/mcp/security.md#security-model)
  on access rights, publishing and deleting, and [Options](https://github.com/Epinova/opticli/blob/main/docs/reference/mcp/configuration.md#options)
  (`AllowPublish`, `AllowDelete`) for your developer

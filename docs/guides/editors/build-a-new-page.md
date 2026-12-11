---
title: Build a new page with your assistant
summary: Give your assistant a brief and have it create a new page under the right parent as a draft, with its text, images and blocks, ready for you to review and publish when you say so.
audience: editors
group: Work on content
order: 14
written-for: 0.40.4
---

You have a brief: a heading, some text, perhaps a few images. Your assistant can turn it into a new page in the CMS,
of a type the parent page allows, with the fields filled in, images uploaded and blocks added. Everything it saves is a
draft. By the end of this guide the new page is in the page tree as a draft, you have reviewed it in the CMS, and it
has gone live when you asked for it. The examples add a news article below the Alloy site's "News" page.

## Before you start

- Your assistant is connected to the site ([Connect your assistant to the CMS](connect-your-assistant.md)), and you
  allowed it to create content and change drafts.
- You may create pages below the parent in the CMS. The assistant can create a page only where you could, and only of
  a type the CMS would offer you there.
- To publish through the assistant, the site must let assistants publish (it doesn't by default), and you must have
  allowed it on the consent page. Otherwise you publish in the CMS; step 7 says what to look out for.

## Steps

### 1. Find the parent and the page types it allows

```prompt
I want to add a news article below the News page. Which page types can I create there, and which fields does that type
have? Which of them are required?
```

The assistant finds the parent page, looks up its page type and tells you which page types may be created below it,
as the CMS's settings for that type say. For the type you want, it lists the fields, which are required, and what kind
of value each takes (a text, rich text, an image, a content area for blocks). If several types are allowed, say which
one to use.

Whether you may create a type also depends on your access rights. The assistant can't see those up front, but the dry
run in step 2 checks them.

### 2. Give the brief and look at the dry run

Paste the brief and say where it goes:

```prompt
Create an article below News called "Alloy Track now works offline". Use this brief:

Heading: Alloy Track now works offline
Intro: Track your projects on the train, on site, or anywhere without a connection.
Body: From today, Alloy Track saves your changes on your device and sends them when you are back online. [...]

Show me what you would save before you save anything.
```

The assistant matches the brief to the page type's fields and does a dry run: the site checks the new page without
saving it. You get each field with the value it would get, and any problems the site found:

- a required field that has no value;
- a page type that isn't allowed below that parent;
- a page type you may not create there, because of the type's access rights.

Nothing is saved yet. Correct the wording, or give what is missing, and ask for a new dry run until it is right.

### 3. Save the page as a draft

```prompt
That looks good. Save it as a draft.
```

The assistant creates the page below the parent as a draft. Nothing is published. It gives you:

- **the edit link**, which opens the draft in the CMS's editing view;
- **the preview link**, which shows the draft as visitors will see it, without the editing tools;
- **the page's public address**, where it will be once it is published.

The edit and preview links open only when you are signed in to the CMS. If the site's own code did something more
when the page was saved (filed it in another folder, say, or changed a value), the assistant tells you; a dry run can't
show that in advance.

> **Note:** Your assistant may look at the draft itself, through a short-lived preview link of its own. That link is
> for the assistant. Review the draft through the edit and preview links.

### 4. Add images

**Images that are already in the CMS.** Name them, or the folder they are in. The assistant can look at an image to
check that it fits, and use it in the page.

**New images.** The assistant uploads each file to the site as a new media item, in the new page's "For this page"
folder or in a media folder you name:

```prompt
Upload the two images I attached to the new article's own folder, and use the first one as the article's image.
```

Things to know:

- **The assistant has to send the file itself.** Whether it can do that with an image you attach in the chat depends on
  your assistant. If it can't, upload the images in the CMS and tell the assistant their names.
- **The site's upload rules apply.** The site sets the largest file an assistant may upload, and may limit which
  kinds of files can be uploaded. Files that could run script when opened from the site (web pages, scripts, SVG
  drawings with script in them) are refused.
- **Alt texts.** If your site's images have a field for alt text, the assistant can fill it in when it uploads the
  image. On sites where they don't (the Alloy sample site is one), the alt text goes where the image is placed, such
  as an image in the page's main text. The assistant can look at an uploaded image and suggest an alt text. See
  [Fix image alt texts with your assistant](image-alt-texts.md).
- **Uploaded images are drafts.** Each one gets an edit link; images have no preview link. Step 7 explains why that
  matters when you publish.

To use the images, the assistant saves a new draft of the page that refers to them. As before, it shows you a dry run
first.

### 5. Add blocks where they help

If the page type has a content area, the assistant can add blocks to it, such as a teaser or a call to action:

```prompt
Add a teaser block at the end of the article's content area that points to the Alloy Track page.
```

It shows a dry run, then saves the page as a new draft. Where the new block is kept depends on how your site is set
up: in the page itself, or as a block of its own in the page's "For this page" folder.
[Add blocks to a page with your assistant](add-blocks-to-a-page.md) explains the difference and what it means for
publishing.

### 6. Review the draft in the CMS

Open the edit link. Check:

- **in the page tree**, that the new page is below the right parent and is not published;
- **in the assets pane**, under **For this page**, the images the assistant uploaded there and, on sites that keep new
  blocks there, the new blocks;
- **in the form**, every field against your brief, and the images and their alt texts.

Then open the preview link to see the page as visitors will. Ask the assistant for changes as often as you like; each
change is a new draft, shown to you as a dry run first.

### 7. Publish when you say so

When the page is right, publish it in the CMS, or ask the assistant:

```prompt
Publish the "Alloy Track now works offline" article, and the images you uploaded for it.
```

The assistant first checks the publish without saving anything, tells you what goes live, and asks you to confirm. It
publishes only after you say yes.

- **Images go live separately.** Publishing the page doesn't publish the images the assistant uploaded: they stay
  drafts until they are published themselves. Ask the assistant to publish them too, as in the example, or publish
  them in the CMS.
- **Blocks.** Where the site keeps new blocks in the page's "For this page" folder, publishing the page through the
  assistant also publishes the blocks the page shows that have never been published. See
  [Add blocks to a page with your assistant](add-blocks-to-a-page.md).
- **Publishing is off for assistants** (the default, unless your developer turned it on). The assistant says so and
  leaves the drafts for you. Publish the page in the CMS, and publish the uploaded images and any new blocks in the
  page's "For this page" folder as well.
- **The page has an approval sequence** (usually set on the parent or higher up). The assistant can't publish past
  the reviewers. It offers to send the page
  for review instead. See [When someone else has changes on the page](someone-elses-draft.md).

The assistant's answer has the page's public address. Open it to see the live page.

## Building a whole section

When the new page is one of several (a section with a few pages, or a campaign), ask the assistant to save them all in
a CMS project, so you review them together and they go live together. See
[Collect changes in a project and publish them together](collect-changes-in-a-project.md).

## Changing your mind

You can ask the assistant to throw away the newest draft of the page. A page that has never been published can't be
removed that way, though: its first version always stays. To get rid of the whole page, move it to the recycle bin,
in the CMS or through the assistant where the site allows it. See
[Move, unpublish and remove pages with your assistant](move-and-remove-pages.md).

## If something goes wrong

| What you see | What to do |
|---|---|
| "… is not allowed below …" | The parent's page type doesn't allow that type below it. Ask the assistant which types are allowed (step 1), or choose another parent. |
| "You may not create … content here" | The page type's access rights don't let you create it. Ask your CMS administrator, or use another type. |
| "The CMS refused this for your access rights" | You don't have the access this needs on the parent or the page, such as Create or Publish. Ask your CMS administrator, or someone who has the access. |
| A required field is listed as a problem in the dry run | Give the assistant a value for it, then ask for a new dry run. |
| "This site doesn't allow uploading … files" | Convert the file to one of the formats the assistant says the site allows, or upload it in the CMS. |
| "The file is larger than this site lets assistants upload" | Make the image smaller, or upload it in the CMS. |
| An upload is refused because the file "could run script" | Upload a plain image instead, or upload the file in the CMS if the site should have it. |
| The assistant can't upload an image you attached | Upload it in the CMS and tell the assistant its name. |
| "This site doesn't let assistants publish" | Review the drafts and publish them in the CMS: the page, its uploaded images and any new blocks of its own. |
| "… is not the latest version" | Someone saved the page while the assistant worked on it. Ask the assistant to read the page again and redo the change. |
| The published page is missing an image | The image is probably still a draft. Ask the assistant to publish it, or publish it in the CMS. |

## Related

- [Add blocks to a page with your assistant](add-blocks-to-a-page.md)
- [Fix image alt texts with your assistant](image-alt-texts.md)
- [When someone else has changes on the page](someone-elses-draft.md)
- [Collect changes in a project and publish them together](collect-changes-in-a-project.md)
- [Move, unpublish and remove pages with your assistant](move-and-remove-pages.md)
- [Opticli for editors](https://epinova.github.io/opticli/editors/)
- Reference: [Arguments](https://github.com/Epinova/opticli/blob/main/docs/reference/mcp/tools.md#arguments) of the
  module's tools and [Security model](https://github.com/Epinova/opticli/blob/main/docs/reference/mcp/security.md#security-model),
  which covers uploads and preview links

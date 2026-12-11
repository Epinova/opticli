---
title: Review who may edit what
summary: See where a role may edit or publish across the whole site, where the access rights change, and which roles they use, from the database in one command.
audience: developers
group: Understand a site
order: 12
written-for: 0.40.4
---

An admin sets up area editors: a role that may edit and publish one part of the site and only read the rest. A few
years and many "Apply settings for all subitems" later, nobody knows where that role may still publish, where a child
page took the access away again, or which roles the access rights use at all. Admin mode answers one page at a time.
opticli reads the access rights of the whole tree in one pass and lists the places where they change, so you get the
map. By the end of this guide you know where a role may edit and publish, where the access rights differ from their
parent's, and which roles the site's access rights use.

## Before you start

- opticli 0.40.0 or newer, run from anywhere inside the site's repository.
- A database opticli can read: `opticli doctor` shows which one. These are all reads, so a copy of production works,
  or production itself by name (`--db prod`, see
  [Environments](https://github.com/Epinova/opticli/blob/main/docs/reference/cli/databases.md#environments)).
- Optional: `opticli serve`, so the running site resolves mapped virtual roles such as `CmsEditors` (step 2).

The examples come from opticli's own test site, an Alloy site with an area for the role `EdgeAreaEditors`.

## Steps

### 1. Find where the access rights change

```bash
opticli access --boundaries --under /en/ --text
```

```text
boundaries:
  ref    name          type          kind  path                                            inherited  from   entries                                                       items  root
  -----  ------------  ------------  ----  ----------------------------------------------  ---------  -----  ------------------------------------------------------------  -----  ----
  5      Start         StartPage     page  Start                                           yes        1      Administrators, Everyone, WebAdmins                           67     yes
  10233  Area editors  StandardPage  page  Start / Edge cases / Area editors               no         10233  Administrators, CmsEditors, EdgeAreaEditors, Everyone, WebA…  3
  10237  Off limits    StandardPage  page  Start / Edge cases / Area editors / Off limits  no         10237  Administrators, Creator, Everyone, WebAdmins                  1
  1265   Partners      StandardPage  page  Start / Partners                                no         1265   Administrators, Authenticated, Everyone, WebAdmins            1
roles:
  name             kind  boundaries  items
  ---------------  ----  ----------  -----
  Administrators   role  8           81
  Everyone         role  8           81
  WebAdmins        role  8           81
  CmsEditors       role  1           4
  EdgeAreaEditors  role  1           4
  Authenticated    role  1           2
  Creator          role  1           2
```

(Trimmed: the other sites' start pages below "Edge cases" are rows too, marked `root`.)

Each row is a place where the access rights differ from the parent's, with the entries that apply there and how many
items below it have the same (`items`). Everything else inherits. The pages below "Area editors" have entries of their
own, copied there by "Apply settings for all subitems", but they equal their parent's, so they aren't rows: the map
shows what changes, not what was copied. `roles` lists every name the entries use, with how many rows name it and how
many items those rows cover. It is the answer to "which roles does our access setup use?", also on a site that signs
in with OpenID Connect, where the roles aren't in the database.

Leave out `--under` for the whole tree: the start pages and asset roots are always rows (`root: true`), and a "For this
page" folder that has its page's access rights shows up below the content assets with `assetsOf`, the page it belongs
to. The recycle bin is left out. Use `--text` for a table; the JSON is `{"boundaries": [...], "roles": [...]}`.

### 2. See where one role may edit

```bash
opticli access --role EdgeAreaEditors
```

```json
{"ref":"1","name":"Root","type":"SysRoot","kind":"page","path":"","levels":["Read"],"via":[{"name":"Everyone","kind":"role","levels":["Read"],"mask":1}],"items":0,"from":"1","root":true}
{"ref":"10233","name":"Area editors","type":"StandardPage","kind":"page","path":"Start / Edge cases / Area editors","levels":["Read","Create","Edit","Publish"],"via":[{"name":"EdgeAreaEditors","kind":"role","levels":["Read","Create","Edit","Publish"],"mask":23},{"name":"Everyone","kind":"role","levels":["Read"],"mask":1}],"items":3,"from":"10233"}
{"ref":"10237","name":"Off limits","type":"StandardPage","kind":"page","path":"Start / Edge cases / Area editors / Off limits","levels":["Read"],"via":[{"name":"Creator","kind":"role","levels":["Read","Create","Edit"],"mask":7},{"name":"Everyone","kind":"role","levels":["Read"],"mask":1}],"items":1,"from":"10237","creatorLevels":["Create","Edit"]}
```

(Trimmed: the start pages and asset roots, where the role only reads.)

`levels` is what the role may do there, `via` the entries that give it, and `items` how far it reaches. "Off limits"
takes Edit and Publish away again; the `Creator` entry gives it `creatorLevels`: Create and Edit, but only on pages a
user in the role created. Add `--level Edit` to keep only the rows where the role may edit, or `--level Publish`:

```bash
opticli access --role WebEditors --level Edit
```

```json
{"ref":"10233","name":"Area editors","type":"StandardPage","kind":"page","path":"Start / Edge cases / Area editors","levels":["Read","Create","Edit"],"via":[{"name":"CmsEditors","kind":"role","levels":["Read","Create","Edit"],"mask":7},{"name":"Everyone","kind":"role","levels":["Read"],"mask":1}],"items":3,"from":"10233"}
{"ref":"10239","name":"Area editors","type":"SysContentAssetFolder","kind":"folder","path":"SysContentAssets / Area editors","levels":["Read","Create","Edit"],"via":[{"name":"CmsEditors","kind":"role","levels":["Read","Create","Edit"],"mask":7},{"name":"Everyone","kind":"role","levels":["Read"],"mask":1}],"items":1,"from":"10233"}
```

No entry names `WebEditors`: the role gets Edit through `CmsEditors`, a virtual role the site maps to WebEditors and
WebAdmins (`EPiServer:Cms:MappedRoles`). Only the running site knows that mapping, so this answer needs `opticli
serve`. Without it, opticli matches the role's own entries, `Everyone` and `Authenticated` by name and says so in a
warning; here it would find nothing. The second row is "Area editors"' "For this page" folder, which has the page's
access rights.

### 3. Find the copies

```bash
opticli access --explicit --under /en/edge-cases/area-editors/ --text
```

```text
boundaries:
  ref    name               type          kind  path                                                          inherited  from   entries                                                       items  sameAsParent
  -----  -----------------  ------------  ----  ------------------------------------------------------------  ---------  -----  ------------------------------------------------------------  -----  ------------
  10233  Area editors       StandardPage  page  Start / Edge cases / Area editors                             no         10233  Administrators, CmsEditors, EdgeAreaEditors, Everyone, WebA…  0      no
  10234  Area news          StandardPage  page  Start / Edge cases / Area editors / Area news                 no         10234  Administrators, CmsEditors, EdgeAreaEditors, Everyone, WebA…  0      yes
  10235  Area section       StandardPage  page  Start / Edge cases / Area editors / Area section              no         10235  Administrators, CmsEditors, EdgeAreaEditors, Everyone, WebA…  0      yes
  10237  Off limits         StandardPage  page  Start / Edge cases / Area editors / Off limits                no         10237  Administrators, Creator, Everyone, WebAdmins                  0      no
```

(Trimmed.) `--explicit` lists every item with entries of its own: what admin mode shows as not inherited.
`sameAsParent: true` marks the copies. They do no harm until someone changes the parent and expects the pages below
to follow: they won't, because each has its own entries. To let one follow its parent again, make it inherit with
`opticli access <ref> --inherit` (one item at a time, needs `opticli serve`), or tick "Inherit settings from parent
item" in admin mode.

### 4. Check one item

```bash
opticli access 10234
```

`access <ref>` shows one item's entries, whether they are inherited, and from where: the same answer, for the page you
are looking at. Changing access rights also stays one item at a time (`--grant`, `--revoke`,
`--break-inheritance`); see
[Who may edit what](https://github.com/Epinova/opticli/blob/main/docs/reference/cli/commands.md#who-may-edit-what)
for the fields and the rules.

### 5. Hand it to your coding agent

```prompt
Which parts of the site may the role EdgeAreaEditors publish, and where did someone take that away again?
```

The skill teaches the agent `access --role`, `--boundaries` and `--explicit`, so it answers from these commands and
can compare the map with what you meant to set up. Changes stay one item at a time and only when you ask for them.

## If something goes wrong

| What you see | What to do |
|---|---|
| A mapped role such as `CmsEditors` gives the role nothing, with a warning that it was matched by name | Mapped virtual roles need the running site: start `opticli serve` and run the command again (`meta.source: agent`). |
| A user is in a role, but the role has no rows | opticli answers in roles, as the access rights do; it doesn't read who is in a role. `opticli users roles` counts the members of each role on a site with ASP.NET Identity. |
| Many rows with `sameAsParent: true` | Copies from "Apply settings for all subitems". `--boundaries` leaves them out; `access <ref> --inherit` makes one item inherit again. |
| Catalog content is missing | Commerce keeps catalog content's access rights in its own tables; a warning says so on a Commerce site. |

## Related

- [Tidy up what editors are offered](tidy-content-types.md): who may create each page and block type.
- [Who may edit what](https://github.com/Epinova/opticli/blob/main/docs/reference/cli/commands.md#who-may-edit-what)
  in the reference.

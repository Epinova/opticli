---
title: Tidy up what editors are offered
summary: Find the page and block types nobody uses, who may create each type, and which page types are offered below which, and see whether the code or admin mode sets it.
audience: developers
group: Maintenance
order: 50
written-for: 0.40.4
---

An editor clicks "New page" and gets twenty page types, half of which her role shouldn't create; the "New block" list
has blocks nobody has used in years. Before you remove types or change access rights, you want the whole picture: which
types are unused, who may create each one, which page types are offered below which, and whether that is set in the
code or in admin mode. opticli answers all of it from the database and your sources, so the same commands work on a copy
of production. By the end of this guide you have that picture, and know where to make each change.

## Before you start

- opticli 0.40.2 or newer, run from anywhere inside the site's repository.
- A database opticli can read: `opticli doctor` shows which one. To look at production, read it by name
  (`--db prod`, see
  [Environments](https://github.com/Epinova/opticli/blob/main/docs/reference/cli/databases.md#environments)); these are
  all reads.
- Optional: `opticli serve`, so the running site answers instead of the database and a scan of your sources. It sees
  classes from packages and resolves mapped roles such as `CmsEditors`. Without it, every answer comes with a warning
  saying what the scan can't see.

## Steps

### 1. Find the types nobody uses

```bash
opticli types --kind block --unused --access
```

```json
{"name":"ContactBlock","kind":"block","instances":0,"create":[{"name":"Everyone","kind":"role"}],"createFrom":"default","availableInEditMode":true}
{"name":"SiteLogotypeBlock","kind":"block","instances":0,"create":[{"name":"Everyone","kind":"role"}],"createFrom":"default","availableInEditMode":false}
```

`--unused` keeps the types no content uses (`instances: 0`; on CMS 13 also not used inline in a Visual Builder page).
`--access` adds who may create each one. A type with `availableInEditMode: false` is offered to nobody already, so
it isn't what clutters the list. Use `--kind page` for page types. Before you remove a type's class, check that nothing
references it: `opticli where-used --type ContactBlock` and `opticli allowed-in ContactBlock`.

### 2. See who may create a type

```bash
opticli types --kind page --access
```

```json
{"name":"ArticlePage","kind":"page","instances":5,"create":[{"name":"Everyone","kind":"role"}],"createFrom":"default","availableInEditMode":true}
{"name":"LandingPage","kind":"page","instances":1,"create":[{"name":"Everyone","kind":"role"}],"createFrom":"default","availableInEditMode":true}
{"name":"StandardPage","kind":"page","instances":35,"create":[{"name":"Everyone","kind":"role"}],"createFrom":"default","availableInEditMode":true}
```

Alloy restricts none of its types, so each is open to `Everyone` and `createFrom` is `default`. On your site,
`create` lists the roles, users and visitor groups that may create content of the type, for example
`[{"name":"WebAdmins","kind":"role"}]`. `createFrom` says where that is set, and so where to change it:

| `createFrom` | Set in | Change it |
|---|---|---|
| `code` | `[Access(Roles = "...")]` on the class, at `createSource` | in the code; the site picks it up when it starts |
| `stored` | admin mode, on the content type | in admin mode, or set it back there to what the code gives |
| `default` | neither: everyone may create it | add `[Access]` to the class, or set it in admin mode |

Admin mode wins over the code. On CMS 12 a stored "Everyone" also wins over an `[Access]` you add later, so set the
type back in admin mode after adding one; CMS 13 lets the code's `[Access]` take its place.

### 3. List what one role may create

```bash
opticli types --kind page --role WebEditors
```

```json
{"name":"LandingPage","kind":"page","instances":1,"create":[{"name":"Everyone","kind":"role"}],"createFrom":"default","availableInEditMode":true,"via":["Everyone"]}
{"name":"StandardPage","kind":"page","instances":35,"create":[{"name":"Everyone","kind":"role"}],"createFrom":"default","availableInEditMode":true,"via":["Everyone"]}
```

`via` names the entries that give the role Create. `Everyone` and `Authenticated` count for every role. A mapped role
such as `CmsEditors` (`EPiServer:Cms:MappedRoles` in the site's configuration) is resolved only by the running site:
with `opticli serve`, a type only `CmsEditors` may create is listed with `"via":["CmsEditors"]`; without it, that type
is missing, and a warning says so. opticli doesn't list who is in a
role: the answer is in roles, as the access rights are.

A type's access rights say who may create it; the content's access rights say where. To see where in the tree the role
may create, edit and publish, see [Review who may edit what](review-who-may-edit-what.md).

### 4. See which page types are offered below a page type

```bash
opticli type StartPage
```

```json
{"name":"StartPage","access":{"create":[{"name":"Everyone","kind":"role"}],"createFrom":"default","availableInEditMode":true},
 "children":{"availability":"specific","allowed":["ArticlePage","ContainerPage","LandingPage","NewsPage","ProductPage","SearchPage","StandardPage"],"from":"stored"}}
```

`children` is what the edit UI offers below a page of this type: `all`, `none`, or `specific` with the `allowed` page
types. Together with the role's list from step 3, it answers "why is she offered this type here": a type is offered
when the parent allows it, her role may create it, and it is available in edit mode.

`from` says where the list is set:

| `from` | Set in |
|---|---|
| `code` | `[AvailableContentTypes(...)]` on the class or a base class, or another class's `IncludeOn` or `ExcludeOn` naming this type |
| `stored` | admin mode's list of page types allowed below it, merged with the code's: the CMS keeps only what admin mode took away from the code's list and what it added |
| `default` | neither: every page type |

A `typeof(StandardPage)` in `[AvailableContentTypes]` stands for StandardPage and every class derived from it, and an
interface for every class that implements it, so a type can be offered without being named. To take one away for good,
change the code; a change in admin mode stays until someone resets it there.

### 5. Hand it to your coding agent

```prompt
Editors are offered too many types. List the unused block and page types with who may create them, then the page
types WebEditors may create and which page types each allows below it. For each, say whether code or admin mode sets it,
and propose the code changes.
```

The skill teaches the agent `types --access`, `types --role` and `type`'s `access` and `children`, so it runs these
commands, reads `createSource` to find the attributes, and proposes `[Access]` and `[AvailableContentTypes]` changes
in the code. Changes in admin mode stay yours: opticli doesn't change a type's access rights.

## If something goes wrong

| What you see | What to do |
|---|---|
| A warning that the answer is the database's and the sources' | `opticli serve` isn't running (or runs an older opticli). The answer is right for your own classes; start `serve` for packages' classes and mapped roles. |
| A warning that some classes aren't in the site's sources | Those types come from a package. What its code sets isn't seen without the site; start `opticli serve`. |
| `--role` misses types a mapped role such as `CmsEditors` may create | Mapped virtual roles need the running site: start `opticli serve`. |
| A type you removed from the code is still listed | The CMS keeps a type while content uses it. `opticli types --orphaned` lists such types. |

## Related

- [Who may create a type](https://github.com/Epinova/opticli/blob/main/docs/reference/cli/commands.md#who-may-create-a-type)
- [Review who may edit what](review-who-may-edit-what.md): where a role may edit and publish content, across the tree
- [Orphaned content types and properties](https://github.com/Epinova/opticli/blob/main/docs/reference/cli/database-maintenance.md#orphaned-content-types-and-properties)
- [Find content and the code behind it](find-content-and-code.md)
- [Work on a restored production database](restored-production-database.md)
- [Shared databases and drift](../how-it-works/shared-databases-and-drift.md)
- [Find out what was deleted and bring it back](bring-back-deleted-content.md)

# Media rights

[بالعربية](rights.ar.md)

Every media item records **under what terms its file may be used**. Media keeps this next to the file's texts and
keywords; Storage keeps the bytes and the access lists.

## What is recorded

| Field | API name | Meaning |
| --- | --- | --- |
| Licence | `licence` | One of `Unknown` (not recorded, the default), `Own` (own work), `Agency`, `Licensed` (bought or contracted), `CcBy`, `CcBySa`, `PublicDomain` (public domain or CC0), `Other` |
| Licence note | `licenceNote` | Free text, up to 500 characters: contract number, licence version, what "Other" means |
| Rights holder | `holder` | Who holds the rights: photographer, agency, archive (200) |
| Source or agency | `source` | Where the file came from: agency, feed, contributor (200) |
| Credit requirement | `creditRequired` | `true` the credit must be shown, `false` it need not be, `null` not recorded |
| Usage restrictions | `restrictions` | What the file may not be used for: regions, platforms, number of uses, embargo (2000) |
| Valid from | `validFrom` | The first instant the file may be used; empty: from the start |
| Expires at | `expiresAt` | The **first instant the file may no longer be used**; empty: no expiry recorded |

Items described before rights existed have `Unknown` and no dates (the migration `MediaRights` adds the columns with
that default). The rights holder and source are searchable like the texts.

In the client, people pick days. "Valid from" is the start of that day and "Valid until (last day)" is the last day the
file may be used, saved as the start of the next day, in the user's time zone.

## State

The state is computed when an answer is made, never stored. It is checked in this order:

1. `Expired`: `expiresAt` has passed.
2. `NotYetValid`: `validFrom` is still to come.
3. `Expiring`: `expiresAt` is within the warning period (setting `Media:RightsWarningDays`, 30 days by default).
4. `Unknown`: the licence is not recorded.
5. `Valid`: otherwise.

Answers also carry `daysLeft`, the whole days until `expiresAt`. It is negative once the rights have expired and null
without an expiry.

## Who may do what

- Anyone who can see a file in Storage (Read extended attributes) sees its rights.
- **`media.rights`** records and changes rights on any file its holder can see. Write extended attributes are not
  needed, because rights are Media's data, not the file's. A rights desk can therefore manage them without write
  access to every folder.
- Every change bumps the item's version, which is the same concurrency token as the texts. The change leaves a history
  row with the field names (`licence`, `licence-note`, `rights-holder`, `rights-source`, `credit-required`,
  `restrictions`, `valid-from`, `expires`) and publishes `media.rights-changed.v1`.

## Where it shows

- **Media page:** a Rights filter offers expiring within 30 days, expired, not yet valid, not recorded and valid. A
  Licence filter is next to it. Cards carry a badge for expiring, expired and not yet valid. The sheet shows the
  rights and offers **Rights…** to people with `media.rights`.
- **`Module.Media/rights` dialog:** the editor. It is read only without `media.rights`.
- **Describe dialog:** shows the rights read only. Its history names rights changes.
- **Asset picker** (`Module.Media/pick-asset`): every `files[].media` gets `rights` with the state at the moment it was
  picked. Picking an expired file is not refused; publishing a post that uses it is (see [takedown.md](takedown.md)).
- **Files explorer details pane:** shows licence, rights holder and the end date (UTC).

## Expiry and takedown

Warnings before expiry, the publish check that refuses expired files and withdrawal are described in
[takedown.md](takedown.md).

## Accessibility

- Every field has a visible label.
- Help texts are tied to their inputs with `aria-describedby`.
- Errors use `role="alert"`.
- State badges always say their state in words, so colour is never the only signal.
- Free texts (holder, source, note, restrictions) use `dir="auto"`, so Latin names read correctly in Arabic.
- The Media page's sheet takes focus when it opens and closes with Escape.
- Layout uses logical properties only, so it mirrors in RTL.

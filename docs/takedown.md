# Takedown and expiry

[بالعربية](takedown.ar.md)

Withdrawing takes a file, or one version of it, out of public use. **Storage does the withdrawing**: it stops serving
the bytes. Media is where a person decides it from the file's rights, warns before rights end, and refuses to publish
posts that still use such a file.

## Who may do what

- **`media.takedown`** opens "Withdraw…", and receives the "rights ended" reminders.
- Storage also asks the caller for **`storage.withdraw`** (or a storage administrator). Grant both.
- Everyone who can see a file sees that it is withdrawn, and why (the reason class).
- A withdrawal is ended (**reinstated**) in Files, not in Media.

## Withdrawing

On the Media page, open a file and choose **Withdraw…**. The dialog `Module.Media/withdraw` (parameters `{ id }`,
result `{ changed: [id] }`) shows:

- the file's rights (licence, holder, expiry);
- the published posts that use it (Storage's holds with owner `content`), each opening in a new tab;
- earlier withdrawals.

Then choose **what** (the whole file, the default, or one version), a **reason** (`Legal`, `Rights` or `Editorial`) and
a **note** (up to 1000 characters). Copies that browsers or apps already saved cannot be recalled.

A withdrawn file has a badge in search results and on its sheet, the **Withdrawn only** filter lists such files, and
the asset picker leaves out files whose current version is withdrawn. A file that was never described gets a media item
when it is withdrawn here, so it can be found. A file withdrawn elsewhere that nobody ever described is not listed in
Media's search: Media keeps its status, but has no item for it.

## Reminders before and at expiry

A job runs for each tenant shortly after the module starts, then every `Media:ExpiryCheckInterval` (a day).

| Rights | Work item type | For |
| --- | --- | --- |
| end within `Media:RightsWarningDays` (30) | `media/rights-expiring` | whoever recorded the rights; else the `media.takedown` holders |
| have ended | `media/rights-expired` (the warning is closed) | the `media.takedown` holders; else whoever recorded the rights |

There is one work item per file and person, in the platform's **My work**. Its link opens `/media?file={id}`. It is
raised once per end date and closes when the rights' end changes, the whole file is withdrawn or deleted, or its person
chooses **Dismiss reminder**.

## Automatic withdrawal

**Off by default.** With it on, the job withdraws the whole file (reason `Rights`) when its rights end. It does so once
per end date, so a person's reinstatement stays.

| Setting | Meaning |
| --- | --- |
| `Media:AutoWithdrawOnExpiry` | default for every tenant (`false`) |
| `Media:Tenants:{tenant}:AutoWithdrawOnExpiry` | one tenant's own choice |
| `Media:ServiceAuthority`, `Media:ServiceClientId`, `Media:ServiceClientSecret` | Media's service client (client credentials), needed only for automatic withdrawal. It needs `storage.access` and `storage.withdraw` |

## The publish check

Media declares the publish check `media`. Content asks it before publishing a post. It blocks with:

| Rule | When |
| --- | --- |
| `asset-withdrawn` | the post uses a file that is withdrawn (the whole file, or its current version) |
| `asset-rights-expired` | the post uses a file whose rights ended |

It looks for file ids in the document's content and style and in the translations being published. The placeholder a
withdrawal leaves (`{ "withdrawn": {…} }`) does not count. While the tenant has no withdrawn and no expired file, it
passes without reading anything. Otherwise it reads the post and Storage **as the caller**; if it cannot (for example a
publication started by a job), the check fails and the post is not published.

## API

| Method and route (under `/api/media`) | Does |
| --- | --- |
| `GET /files/{fileId}/takedown` | versions, rights, posts that use the file (`postsKnown: false` when Storage does not say) and withdrawals. Needs `media.takedown` |
| `POST /files/{fileId}/withdraw` `{ version, reason, note }` | withdraws through Storage; `version: null` is the whole file. Needs `media.takedown` and `storage.withdraw` |
| `POST /files/{fileId}/reminders/dismiss` | closes the caller's own reminders about the file |
| `GET /search?withdrawn=` | `true` only withdrawn files, `false` leaves them out |

Every file in an answer carries `takedown`: `withdrawn` (the whole file), `currentVersionWithdrawn`, `reason`, `at`,
`versions` (withdrawn on their own), `canTakedown` and `hasReminder`.

## Events

Media subscribes to `storage.file-withdrawn.v1` and `storage.file-reinstated.v1`, so its status is right wherever the
withdrawal was made. As in Storage, a reinstatement without a version ends the whole file's withdrawal only.

A whole-file withdrawal for a **legal** or **rights** reason also covers versions uploaded later. After an **editorial**
one, a new version starts clean: on `storage.file-versioned.v1` Media stops treating the file as withdrawn (the older
versions stay withdrawn in Storage, where the withdrawal can still be reinstated).

## Accessibility

The dialog's fields have visible labels, the scope choice is a `fieldset` with a legend, badges always say their state
in words, links that open a new tab say so, free texts take their own direction, and the layout mirrors in Arabic.

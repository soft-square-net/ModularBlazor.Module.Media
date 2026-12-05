namespace soft.square.net.Module.Media.Dialogs;

/// <summary>
/// The dialogs this module provides to every module (IModuleDialogs). Other modules do not reference this assembly:
/// the id and the JSON shapes are the contract.
/// </summary>
public static class MediaDialogs
{
    /// <summary>
    /// Describe files: texts per language (description, alt text, caption, credit) and keywords (Keywords concepts)
    /// for one file; keywords to add and remove for several. Parameters <c>{ ids: [file ids], folderId?, suggestions?:
    /// [names] }</c> (<c>suggestions</c>: names offered when choosing keywords, such as a post's own keywords). Result
    /// <c>{ changed: [file ids] }</c>; cancelled when nothing was saved. It provides Storage's <c>storage:file-action</c>
    /// and <c>storage:after-upload</c>, so the Files explorer offers it.
    /// </summary>
    public const string Describe = "Module.Media/describe";

    /// <summary>
    /// One file's rights: licence, rights holder, source, credit requirement, usage restrictions, valid from and until.
    /// Editable with <c>media.rights</c>, read only otherwise. Parameters <c>{ id }</c> (or <c>{ ids: [id] }</c>, or the
    /// file handler parameters <c>{ file: { id } }</c>). Result <c>{ changed: [file id] }</c>; cancelled when nothing
    /// was saved.
    /// </summary>
    public const string Rights = "Module.Media/rights";

    /// <summary>
    /// Withdraw a file or one version of it from public use: shows its rights and the published posts that use it, asks
    /// for a reason class (legal, rights, editorial) and a note. Needs <c>media.takedown</c> (and Storage's
    /// <c>storage.withdraw</c>). Parameters <c>{ id }</c>. Result <c>{ changed: [file id] }</c>; cancelled when nothing
    /// was withdrawn.
    /// </summary>
    public const string Withdraw = "Module.Media/withdraw";

    /// <summary>
    /// Find a file by what was written about it. Parameters <c>{ folderId? }</c> (the open folder: offers "In this folder
    /// only"). Result <c>{ fileId, folderId }</c>, the chosen file. It provides Storage's <c>storage:search</c>, so the
    /// Files explorer shows it as a button and opens the chosen file's folder.
    /// </summary>
    public const string Search = "Module.Media/search";

    /// <summary>
    /// Choose files by searching their descriptions and keywords, with "Browse folders…" for Storage's own picker. It
    /// provides <c>picker:asset</c> and answers exactly like <c>Module.Storage/pick-files</c> (same parameters
    /// <c>{ multiple?, selected?, accept?, folderId?, publicOnly? }</c>, same result <c>{ ids, items: [{ id, text,
    /// thumbnailUrl, url }], files: [{ id, name, size, contentType, version, folderId, publicUrl }] }</c>), and adds
    /// what Media knows to each file: <c>files[].media = { texts: [{ language, description, altText, caption, credit }],
    /// keywords: [{ id, nameAr, nameEn }], rights: { licence, holder, source, creditRequired, restrictions, validFrom,
    /// expiresAt, state } }</c>, the defaults a block may show (alt text, caption, credit) and the terms of use.
    /// Parameter <c>suggestions?: [names]</c>: keywords to search with first (a post's own keywords).
    /// </summary>
    public const string PickAsset = "Module.Media/pick-asset";

    /// <summary>Storage's file picker, for "Browse folders…" (Module.Storage's dialog contract).</summary>
    public const string StoragePickFiles = "Module.Storage/pick-files";

    /// <summary>Keywords' concept picker (Module.Keywords' dialog contract).</summary>
    public const string PickConcepts = "Module.Keywords/pick-concepts";

    /// <summary>
    /// Keywords' dialog that creates a concept from a suggested name (or finds the one already there), for the names
    /// "Suggest with AI" proposes that are no concept yet: parameters <c>{ name, language? }</c>, result <c>{ ids,
    /// concepts: [{ id, name, type, slug }], created }</c> (Module.Keywords' dialog contract).
    /// </summary>
    public const string CreateConcept = "Module.Keywords/create-concept";
}

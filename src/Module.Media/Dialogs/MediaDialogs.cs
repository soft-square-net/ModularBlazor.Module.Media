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

    /// <summary>Keywords' concept picker (Module.Keywords' dialog contract).</summary>
    public const string PickConcepts = "Module.Keywords/pick-concepts";
}

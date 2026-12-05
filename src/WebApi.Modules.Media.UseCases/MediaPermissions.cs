namespace soft.square.net.WebApi.Modules.Media.UseCases;

/// <summary>
/// The module's permissions. <see cref="Access"/> only opens the door, like Storage's <c>storage.access</c>: which files someone may see
/// described or describe is decided by each file's access list in Storage (Read extended attributes to see,
/// Write extended attributes to change; Storage's Read and Write presets include them).
/// <see cref="Rights"/> lets someone record and change a file's rights (licence, holder, source, credit, restrictions,
/// validity) on any file they can see; everyone who can see a file sees its rights.
/// <see cref="Takedown"/> lets someone withdraw a file; its holders are told when a file's rights have ended.
/// </summary>
public static class MediaPermissions
{
    public const string Access = "media.access";
    public const string Rights = "media.rights";
    public const string Takedown = "media.takedown";

    public static IReadOnlyList<PermissionDefinition> All { get; } =
    [
        new(Access, "Use Media: see, search and describe (keywords, descriptions, alt text) the files Storage lets you read or change."),
        new(Rights, "Manage media rights: record and change the licence, rights holder, source, credit requirement, usage restrictions and validity dates of the files you can see."),
        new(Takedown, "Withdraw media: take a file or one of its versions out of public use (Storage also asks for storage.withdraw), and get the reminders when rights end."),
    ];
}

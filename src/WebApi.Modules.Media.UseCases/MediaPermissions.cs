namespace soft.square.net.WebApi.Modules.Media.UseCases;

/// <summary>
/// The module's permission. It only opens the door, like Storage's <c>storage.access</c>: which files someone may see
/// described or describe is decided by each file's access list in Storage (Read extended attributes to see,
/// Write extended attributes to change; Storage's Read and Write presets include them).
/// </summary>
public static class MediaPermissions
{
    public const string Access = "media.access";

    public static IReadOnlyList<PermissionDefinition> All { get; } =
    [
        new(Access, "Use Media: see, search and describe (keywords, descriptions, alt text) the files Storage lets you read or change."),
    ];
}

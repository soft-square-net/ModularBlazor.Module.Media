using Carter;
using soft.square.net.WebApi.Modules.Media.Web.Files;

namespace soft.square.net.WebApi.Modules.Media.Web;

/// <summary>
/// The module's route table, and its only Carter module (mapped under <c>/api/media</c>). Every route needs
/// <c>media.access</c> (rights changes and the rights-due list also <c>media.rights</c>, checked by their use cases); which files someone may see or describe is then decided by Storage's access list of each file.
/// </summary>
public sealed class MediaRoutes : ICarterModule
{
    public void AddRoutes(IEndpointRouteBuilder app)
    {
        var media = app.MapGroup("").AddEndpointFilter<MediaProblemsFilter>().RequirePermission(MediaPermissions.Access);
        var files = media.MapGroup("/files").WithTags("Files");
        GetFiles.Map(files);
        Describe.Map(files);
        ChangeKeywords.Map(files);
        History.Map(files);
        SetRights.Map(files);
        TakedownInfo.Map(files);
        Withdraw.Map(files);
        DismissReminders.Map(files);
        RightsDue.Map(media.MapGroup("/rights").WithTags("Rights"));
        Search.Map(media.MapGroup("").WithTags("Search"));
    }
}

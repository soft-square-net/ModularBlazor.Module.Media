using Microsoft.AspNetCore.Mvc;
using soft.square.net.WebApi.Modules.Media.Core.MediaAggregate;
using soft.square.net.WebApi.Modules.Media.Core.TakedownAggregate;
using soft.square.net.WebApi.Modules.Media.UseCases.Media;
using soft.square.net.WebApi.Modules.Media.UseCases.Takedown;

namespace soft.square.net.WebApi.Modules.Media.Web.Files;

/// <summary>POST /files: several files with their texts and keywords (files you cannot see in Storage are left out).</summary>
public sealed class GetFiles : IEndpoint
{
    public sealed record FilesRequest(IReadOnlyList<Guid> FileIds);

    public static RouteHandlerBuilder Map(IEndpointRouteBuilder files) =>
        files.MapPost("", async (FilesRequest request, ISender sender, CancellationToken ct) =>
                (await sender.Send(new GetMediaQuery(request.FileIds ?? []), ct)).ToOkResult())
            .WithName("Media_GetFiles")
            .WithSummary("Up to 200 files with their descriptions, alt text, captions, credits and keywords; version 0: not described yet.");
}

/// <summary>PUT /files/{fileId}: save a file's texts and keywords (Write extended attributes on the file in Storage).</summary>
public sealed class Describe : IEndpoint
{
    public sealed record DescribeRequest(int Version, IReadOnlyList<MediaTextValues>? Texts, IReadOnlyList<int>? ConceptIds);

    public static RouteHandlerBuilder Map(IEndpointRouteBuilder files) =>
        files.MapPut("/{fileId:guid}", async (Guid fileId, DescribeRequest request, ISender sender, CancellationToken ct) =>
                (await sender.Send(new DescribeMediaCommand(fileId, request.Version, request.Texts ?? [], request.ConceptIds ?? []), ct)).ToOkResult())
            .WithName("Media_Describe")
            .WithSummary("Replace a file's texts (ar, en) and keywords (Keywords concept ids); version is the one you read (0: new).");
}

/// <summary>POST /files/keywords: add and remove keywords on several files at once.</summary>
public sealed class ChangeKeywords : IEndpoint
{
    public sealed record KeywordsRequest(IReadOnlyList<Guid> FileIds, IReadOnlyList<int>? Add, IReadOnlyList<int>? Remove);

    public static RouteHandlerBuilder Map(IEndpointRouteBuilder files) =>
        files.MapPost("/keywords", async (KeywordsRequest request, ISender sender, CancellationToken ct) =>
                (await sender.Send(new ChangeKeywordsCommand(request.FileIds ?? [], request.Add ?? [], request.Remove ?? []), ct)).ToOkResult())
            .WithName("Media_ChangeKeywords")
            .WithSummary("Add and remove keywords on up to 200 files, keeping their other keywords; files you may not change are skipped.");
}

/// <summary>GET /files/{fileId}/history: who changed the file's texts and keywords, and when.</summary>
public sealed class History : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder files) =>
        files.MapGet("/{fileId:guid}/history", async (Guid fileId, ISender sender, CancellationToken ct, int take = 50) =>
                (await sender.Send(new MediaHistoryQuery(fileId, take), ct)).ToOkResult())
            .WithName("Media_History")
            .WithSummary("A file's description history, newest first.");
}

/// <summary>PUT /files/{fileId}/rights: record or change a file's rights (media.rights).</summary>
public sealed class SetRights : IEndpoint
{
    public sealed record RightsRequest(int Version, MediaRightsValues Rights);

    public static RouteHandlerBuilder Map(IEndpointRouteBuilder files) =>
        files.MapPut("/{fileId:guid}/rights", async (Guid fileId, RightsRequest request, ISender sender, CancellationToken ct) =>
                (await sender.Send(new SetRightsCommand(fileId, request.Version, request.Rights), ct)).ToOkResult())
            .WithName("Media_SetRights")
            .WithSummary("Replace a file's rights (licence, holder, source, credit requirement, restrictions, valid from, expires at); needs media.rights; version is the one you read (0: new).");
}

/// <summary>GET /files/{fileId}/takedown: what "Withdraw…" shows (media.takedown).</summary>
public sealed class TakedownInfo : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder files) =>
        files.MapGet("/{fileId:guid}/takedown", async (Guid fileId, ISender sender, CancellationToken ct) =>
                (await sender.Send(new TakedownInfoQuery(fileId), ct)).ToOkResult())
            .WithName("Media_TakedownInfo")
            .WithSummary("A file's versions, rights, the published posts that use it and its withdrawals; needs media.takedown.");
}

/// <summary>POST /files/{fileId}/withdraw: take a file or one version out of public use (media.takedown).</summary>
public sealed class Withdraw : IEndpoint
{
    public sealed record WithdrawFileRequest(int? Version, WithdrawalReason Reason, string? Note);

    public static RouteHandlerBuilder Map(IEndpointRouteBuilder files) =>
        files.MapPost("/{fileId:guid}/withdraw", async (Guid fileId, WithdrawFileRequest request, ISender sender, CancellationToken ct) =>
                (await sender.Send(new WithdrawMediaCommand(fileId, request.Version, request.Reason, request.Note), ct)).ToOkResult())
            .WithName("Media_Withdraw")
            .WithSummary("Withdraw a file (version null: the whole file) in Storage, with a reason (Legal, Rights, Editorial) and a note; needs media.takedown and storage.withdraw.");
}

/// <summary>POST /files/{fileId}/reminders/dismiss: close your own rights reminders about a file.</summary>
public sealed class DismissReminders : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder files) =>
        files.MapPost("/{fileId:guid}/reminders/dismiss", async (Guid fileId, ISender sender, CancellationToken ct) =>
                (await sender.Send(new DismissRemindersCommand(fileId), ct)).ToOkResult())
            .WithName("Media_DismissReminders")
            .WithSummary("Close your own open rights reminders about a file; answers how many.");
}

/// <summary>GET /search: the files you can see, by words, keywords, type, upload date, uploader, folder and rights.</summary>
public sealed class Search : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder app) =>
        app.MapGet("/search", async (ISender sender, CancellationToken ct, string? q = null, [FromQuery] int[]? conceptIds = null,
                    [FromQuery] MediaKind[]? kinds = null, DateTimeOffset? from = null, DateTimeOffset? to = null, string? uploadedBy = null,
                    Guid? folderId = null, int skip = 0, int take = 20, bool publicOnly = false, RightsState? rights = null,
                    [FromQuery] RightsLicence[]? licences = null, int? expiringDays = null, bool? withdrawn = null) =>
                (await sender.Send(new SearchMediaQuery(q, conceptIds, kinds, from, to, uploadedBy, folderId, skip, take, publicOnly,
                    rights, licences, expiringDays, withdrawn), ct)).ToOkResult())
            .WithName("Media_Search")
            .WithSummary("Files by their descriptions, alt text, captions, credits, keywords (any label or synonym), name and rights state or licence; newest uploads first.");
}

/// <summary>GET /rights/due: files whose rights end soon or ended, soonest first (media.rights).</summary>
public sealed class RightsDue : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder rights) =>
        rights.MapGet("/due", async (ISender sender, CancellationToken ct, DateTimeOffset? before = null, DateTimeOffset? after = null,
                    int skip = 0, int take = 50) =>
                (await sender.Send(new RightsDueQuery(before, after, skip, take), ct)).ToOkResult())
            .WithName("Media_RightsDue")
            .WithSummary("Files you can see whose rights end before 'before' (default: now + the warning period) and after 'after' (default: none), soonest first; needs media.rights.");
}

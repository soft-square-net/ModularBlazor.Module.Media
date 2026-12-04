using Microsoft.AspNetCore.Mvc;
using soft.square.net.WebApi.Modules.Media.Core.MediaAggregate;
using soft.square.net.WebApi.Modules.Media.UseCases.Media;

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

/// <summary>GET /search: the files you can see, by words, keywords, type, upload date, uploader and folder.</summary>
public sealed class Search : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder app) =>
        app.MapGet("/search", async (ISender sender, CancellationToken ct, string? q = null, [FromQuery] int[]? conceptIds = null,
                    [FromQuery] MediaKind[]? kinds = null, DateTimeOffset? from = null, DateTimeOffset? to = null, string? uploadedBy = null,
                    Guid? folderId = null, int skip = 0, int take = 20, bool publicOnly = false) =>
                (await sender.Send(new SearchMediaQuery(q, conceptIds, kinds, from, to, uploadedBy, folderId, skip, take, publicOnly), ct)).ToOkResult())
            .WithName("Media_Search")
            .WithSummary("Files by their descriptions, alt text, captions, credits, keywords (any label or synonym) and name; newest uploads first.");
}

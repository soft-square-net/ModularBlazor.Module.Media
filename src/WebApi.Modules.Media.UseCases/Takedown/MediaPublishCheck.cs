using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using soft.square.net.WebApi.Contracts.Publishing;
using soft.square.net.WebApi.Modules.Media.Core.MediaAggregate;
using soft.square.net.WebApi.Modules.Media.Core.TakedownAggregate;
using soft.square.net.WebApi.Modules.Media.UseCases.Media;

namespace soft.square.net.WebApi.Modules.Media.UseCases.Takedown;

/// <summary>A file a post names, and where.</summary>
public sealed record AssetUse(Guid FileId, string? NodeId, string? Property, string? Culture);

/// <summary>
/// The files a post's document and translations name, without its kind's schema: every id (GUID) in a value or a style,
/// in text too (an image placed in rich text). The publish check only reports the ids Media knows as restricted, so an
/// id of something else never matters. The placeholder a withdrawal leaves (<c>{ "withdrawn": {…} }</c>) does not use
/// the file, and the pinned texts (<c>$assets</c>) are not read.
/// </summary>
public static partial class AssetScan
{
    private const int MaxDepth = 64;

    public static IReadOnlyList<AssetUse> Of(JsonElement document, JsonElement translations, IReadOnlyList<string> cultures)
    {
        var found = new Dictionary<Guid, AssetUse>();
        Node(document, null, found, 0);
        if (translations.ValueKind != JsonValueKind.Array) return [.. found.Values];
        foreach (var translation in translations.EnumerateArray())
        {
            if (translation.ValueKind != JsonValueKind.Object) continue;
            var language = translation.TryGetProperty("language", out var l) && l.ValueKind == JsonValueKind.String ? l.GetString() : null;
            if (cultures.Count > 0 && !cultures.Contains(language ?? "", StringComparer.OrdinalIgnoreCase)) continue;
            if (!translation.TryGetProperty("nodes", out var nodes) || nodes.ValueKind != JsonValueKind.Object) continue;
            foreach (var node in nodes.EnumerateObject())
            {
                if (node.Value.ValueKind != JsonValueKind.Object) continue;
                foreach (var value in node.Value.EnumerateObject())
                    Value(value.Value, node.Name == "$root" ? null : node.Name, value.Name, language, found, 0);
            }
        }
        return [.. found.Values];
    }

    private static void Node(JsonElement node, string? nodeId, Dictionary<Guid, AssetUse> found, int depth)
    {
        if (node.ValueKind != JsonValueKind.Object || depth > MaxDepth) return;
        foreach (var part in (string[])["content", "style"])
            if (node.TryGetProperty(part, out var values) && values.ValueKind == JsonValueKind.Object)
                foreach (var value in values.EnumerateObject())
                    if (value.Name != "$assets") Value(value.Value, nodeId, value.Name, null, found, 0);
        if (!node.TryGetProperty("children", out var children) || children.ValueKind != JsonValueKind.Array) return;
        foreach (var child in children.EnumerateArray())
            Node(child, child.ValueKind == JsonValueKind.Object && child.TryGetProperty("nodeId", out var id) && id.ValueKind == JsonValueKind.String
                ? id.GetString() : null, found, depth + 1);
    }

    private static void Value(JsonElement value, string? nodeId, string property, string? culture, Dictionary<Guid, AssetUse> found, int depth)
    {
        if (depth > MaxDepth) return;
        switch (value.ValueKind)
        {
            case JsonValueKind.String:
                foreach (Match match in Ids().Matches(value.GetString() ?? ""))
                    if (Guid.TryParse(match.Value, out var id) && id != Guid.Empty) found.TryAdd(id, new AssetUse(id, nodeId, property, culture));
                break;
            case JsonValueKind.Array:
                foreach (var item in value.EnumerateArray()) Value(item, nodeId, property, culture, found, depth + 1);
                break;
            case JsonValueKind.Object:
                if (value.TryGetProperty("withdrawn", out var placeholder) && placeholder.ValueKind == JsonValueKind.Object) return;
                foreach (var part in value.EnumerateObject()) Value(part.Value, nodeId, property, culture, found, depth + 1);
                break;
        }
    }

    [GeneratedRegex("[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}")]
    private static partial Regex Ids();
}

/// <summary>
/// Media's publish check (the platform's <see cref="IPublishCheck"/>, declared in the manifest as <c>media</c>): a post
/// that uses a withdrawn file (the whole file, or the version that would be published) or a file whose rights ended is
/// refused, until the file is replaced, reinstated or its rights renewed, or the desk overrides it.
/// <para>While the tenant has no withdrawn and no expired file, it passes without reading anything. Otherwise it reads
/// the post and Storage as the caller, and throws when it cannot: publishing then waits, never goes through unchecked.</para>
/// </summary>
public sealed class MediaPublishCheck(
    IReadRepository<MediaItem> items, IReadRepository<FileWithdrawal> withdrawals, IStorageFiles storage, IPostSource posts, TimeProvider clock)
    : IPublishCheck
{
    public const string ProviderKey = "media";
    public const string WithdrawnRule = "asset-withdrawn";
    public const string ExpiredRule = "asset-rights-expired";

    public string Key => ProviderKey;

    public async Task<PublishCheckResult> CheckAsync(PublishCheckRequest request, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        if ((await withdrawals.ListAsync(new ActiveWithdrawalsSpec(wholeFileOnly: false), ct)).Count == 0
            && (await items.ListAsync(new RightsDueSpec(now, null, 0, 1), ct)).Count == 0)
            return PublishCheckResult.Pass;

        var post = await posts.GetAsync(request.PostId, ct)
                   ?? throw new InvalidOperationException($"The media check could not read post {request.PostId}.");
        var uses = AssetScan.Of(post.Document, post.Translations, request.Cultures);
        if (uses.Count == 0) return PublishCheckResult.Pass;

        var ids = uses.Select(u => u.FileId).ToList();
        var active = (await withdrawals.ListAsync(new WithdrawalsOfSpec(ids), ct)).Where(w => w.Active).ToLookup(w => w.FileId);
        var known = (await items.ListAsync(new MediaByIdsSpec(ids), ct)).ToDictionary(i => i.Id);
        // Only a withdrawn version needs the file's current version.
        var versionOnly = ids.Where(id => active[id].Any() && active[id].All(w => w.FileVersion != FileWithdrawal.WholeFile)).ToList();
        var current = versionOnly.Count == 0
            ? []
            : (await storage.GetAsync(versionOnly, ct)).ToDictionary(f => f.Facts.Id);

        var arabic = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "ar";
        var findings = new List<PublishFinding>();
        foreach (var use in uses)
        {
            var item = known.GetValueOrDefault(use.FileId);
            var name = item?.FileName is { Length: > 0 } n ? n : use.FileId.ToString("D");
            var where = new PublishFindingWhere(use.NodeId, use.Property, use.Culture);
            // A version Media cannot place (Storage does not show the caller the file) counts as the current one.
            var withdrawn = active[use.FileId].Any(w => w.FileVersion == FileWithdrawal.WholeFile
                                                        || !current.TryGetValue(use.FileId, out var file) || file.FileVersion == w.FileVersion);
            if (withdrawn)
                findings.Add(new PublishFinding(WithdrawnRule, PublishCheckLevel.Blocks,
                    arabic ? $"الملف «{name}» محجوب ولا يمكن نشره." : $"The file \"{name}\" is withdrawn and cannot be published.")
                {
                    Fix = arabic ? "استبدل الملف أو اطلب إعادته." : "Replace the file, or ask for it to be reinstated.",
                    Where = where,
                });
            if (item?.RightsExpireAt is { } end && end <= now)
                findings.Add(new PublishFinding(ExpiredRule, PublishCheckLevel.Blocks,
                    arabic ? $"انتهت حقوق استخدام الملف «{name}»." : $"The rights to the file \"{name}\" have ended.")
                {
                    Fix = arabic ? "استبدل الملف أو جدّد حقوقه في الوسائط." : "Replace the file, or renew its rights in Media.",
                    Where = where,
                });
        }
        return new PublishCheckResult(findings);
    }
}

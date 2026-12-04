using soft.square.net.ModularBlazor.Abstractions;

// Default settings of this client module: read by the WebApi's client-modules core module when the file is uploaded.
// It has no page yet (the media search page comes with phase M2): it provides the "Describe…" dialog, which Storage's
// explorer opens on files and after an upload, so it has no route and no menu entry. What each user may do is decided
// by the API (media.access in the user's tenant, then the file's rights in Storage). The API is tenant-bound.
[assembly: ClientModule(Name = "Media", Layout = "default",
    Dependencies = new[] { "WebApi.Modules.Media.Client" }, Styles = new[] { "media.css" })]

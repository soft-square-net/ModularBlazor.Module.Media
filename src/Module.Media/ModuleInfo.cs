using soft.square.net.ModularBlazor.Abstractions;

// Default settings of this client module: read by the WebApi's client-modules core module when the file is uploaded.
// The Media page (/media) finds files by what was written about them. The dialogs are for other modules: "Describe…"
// (Storage's explorer, on files and after an upload), the explorer's search, and the asset picker (picker:asset).
// What each user may do is decided by the API (media.access in the user's tenant, then the file's rights in Storage).
[assembly: ClientModule(Name = "Media", Layout = "default", RoutePrefixes = new[] { "media" },
    Dependencies = new[] { "WebApi.Modules.Media.Client" }, Styles = new[] { "media.css" })]

// Its entry in the main menu, next to Files (a Lucide icon name the shell's sprite carries).
[assembly: MenuLink("media", "Media", "media", Icon = "image", Order = 46)]

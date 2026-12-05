using soft.square.net.ModularBlazor.Abstractions;

// Default settings of this client module: read by the WebApi's client-modules core module when the file is uploaded.
// The Media page (/media) finds files by what was written about them. The dialogs are for other modules: "Describe…"
// (Storage's explorer, on files and after an upload), the explorer's search, and the asset picker (picker:asset).
// What each user may do is decided by the API (media.access in the user's tenant, then the file's rights in Storage).
[assembly: ClientModule(Name = "Media", Layout = "default", RoutePrefixes = new[] { "media" },
    Dependencies = new[] { "WebApi.Modules.Media.Client" }, Styles = new[] { "media.css" })]

// Its entry in the main menu, next to Files (a Lucide icon name the shell's sprite carries).
[assembly: MenuLink("media", "Media", "media", Icon = "image", Order = 46)]

// "Describe…" as a file handler of the platform's "open with" registry (IFileHandlers): a Describe handler for any
// file, taking several at once (Storage's explorer offers it on a selection and after an upload). The dialog still
// provides "storage:file-action" and "storage:after-upload" for Storage versions that do not read file handlers yet.
[assembly: soft.square.net.ModularBlazor.Abstractions.Files.FileHandler("describe", "Describe…", "Module.Media/describe",
    Verb = "describe", MimeTypes = new[] { "*/*" }, Multiple = true, Permissions = new[] { "media.access" }, Icon = "tag")]

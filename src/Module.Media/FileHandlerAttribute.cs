namespace soft.square.net.ModularBlazor.Abstractions.Files;

/// <summary>
/// A copy of the platform's <c>FileHandlerAttribute</c> (ModularBlazor.Abstractions preview.21 and later), so this module
/// declares its "open with" file handler while it builds on preview.20. The server reads the attribute by its full name
/// from the module's metadata, so this copy is read as the platform's. Delete this file when the module moves to the
/// platform packages that ship the attribute (the declaration in ModuleInfo.cs stays as it is).
/// </summary>
[AttributeUsage(AttributeTargets.Assembly, AllowMultiple = true)]
internal sealed class FileHandlerAttribute(string id, string title, string dialog) : Attribute
{
    public string Id { get; } = id;
    public string Title { get; } = title;
    public string Dialog { get; } = dialog;
    public string Verb { get; set; } = "view";
    public string[] MimeTypes { get; set; } = [];
    public string[] Extensions { get; set; } = [];
    public string[] Permissions { get; set; } = [];
    public string? Icon { get; set; }
    public int Priority { get; set; }
    public bool Multiple { get; set; }
}

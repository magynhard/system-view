using System.Reflection;
using SystemView.Core;

namespace SystemView;

public static class Metadata
{
    public const string AppId = VersionInfo.AppId;
    public const string Version = VersionInfo.Version;
    public const string Author = VersionInfo.Author;
    public const string AuthorEmail = VersionInfo.AuthorEmail;
    public const string GitHubRepo = VersionInfo.GitHubRepo;

    private static Gio.Resource? _resource;
    private static bool _registered;

    public static void RegisterResources()
    {
        if (_registered)
        {
            return;
        }

        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("system-view.gresource")
            ?? throw new InvalidOperationException("Embedded resource 'system-view.gresource' not found.");
        using var ms = new MemoryStream();
        stream.CopyTo(ms);
        var bytes = GLib.Bytes.New(ms.ToArray());
        _resource = Gio.Resource.NewFromData(bytes);
        _resource.Register();
        _registered = true;
    }
}

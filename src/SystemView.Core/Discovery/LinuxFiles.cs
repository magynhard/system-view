using System.Text;

namespace SystemView.Core.Discovery;

/// <summary>
/// Root injection keeps discovery testable without probing devices or executing
/// external commands. Flatpak host paths are mapped only for read-only discovery.
/// </summary>
public class LinuxFiles
{
    private readonly string _root;

    public bool Sandboxed { get; }

    public LinuxFiles(string root = "/", bool? sandboxed = null)
    {
        _root = root;
        Sandboxed = sandboxed ?? File.Exists("/.flatpak-info");
    }

    public virtual string ResolvePath(string path)
    {
        if (_root != "/")
        {
            return System.IO.Path.Combine(_root, path.TrimStart('/'));
        }

        if (Sandboxed)
        {
            if (path == "/etc/os-release")
            {
                string[] candidates =
                [
                    "/run/host/os-release",
                    "/run/host/etc/os-release",
                    "/run/host/root/etc/os-release",
                ];
                return candidates.FirstOrDefault(File.Exists) ?? "/run/host/os-release";
            }

            var host = $"/run/host/root{path}";
            if (File.Exists(host) || Directory.Exists(host))
            {
                return host;
            }
        }

        return path;
    }

    public virtual string Read(string path)
    {
        try
        {
            var bytes = ReadStreamBytes(ResolvePath(path));
            return DecodeUtf8Scrubbed(bytes).Trim();
        }
        catch
        {
            return string.Empty;
        }
    }

    public virtual IReadOnlyList<string> Children(string path)
    {
        try
        {
            var resolved = ResolvePath(path);
            return Directory.EnumerateFileSystemEntries(resolved)
                .Select(System.IO.Path.GetFileName)
                .Where(name => !string.IsNullOrEmpty(name))
                .Select(name => name!)
                .OrderBy(name => name, StringComparer.Ordinal)
                .ToList();
        }
        catch
        {
            return [];
        }
    }

    public virtual byte[] ReadBytes(string path)
    {
        try
        {
            return ReadStreamBytes(ResolvePath(path));
        }
        catch
        {
            return [];
        }
    }

    public virtual bool Exists(string path)
    {
        var resolved = ResolvePath(path);
        return File.Exists(resolved) || Directory.Exists(resolved);
    }

    public virtual string HostRead(string path)
    {
        if (!Sandboxed)
        {
            return Read(path);
        }

        try
        {
            var bytes = ReadStreamBytes($"/run/host/root{path}");
            return DecodeUtf8Scrubbed(bytes).Trim();
        }
        catch
        {
            return string.Empty;
        }
    }

    private static byte[] ReadStreamBytes(string resolvedPath)
    {
        // Linux sysfs/procfs pseudo-files report st_size=4096 or 0 regardless of actual
        // readable length, which causes File.ReadAllBytes to throw EndOfStreamException.
        using var stream = new FileStream(resolvedPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var ms = new MemoryStream();
        stream.CopyTo(ms);
        return ms.ToArray();
    }

    public virtual bool HostExists(string path)
    {
        if (!Sandboxed)
        {
            return Exists(path);
        }

        var host = $"/run/host/root{path}";
        return File.Exists(host) || Directory.Exists(host);
    }

    public virtual string LinkName(string path)
    {
        try
        {
            var resolved = ResolvePath(path);
            var info = new FileInfo(resolved);
            var target = info.LinkTarget;
            if (string.IsNullOrEmpty(target))
            {
                var dirInfo = new DirectoryInfo(resolved);
                target = dirInfo.LinkTarget;
            }

            return string.IsNullOrEmpty(target) ? string.Empty : System.IO.Path.GetFileName(target.TrimEnd('/'));
        }
        catch
        {
            return string.Empty;
        }
    }

    public static string DecodeUtf8Scrubbed(ReadOnlySpan<byte> bytes)
    {
        var encoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: false);
        return encoding.GetString(bytes);
    }
}

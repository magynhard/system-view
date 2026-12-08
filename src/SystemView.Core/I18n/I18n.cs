using System.Runtime.InteropServices;

namespace SystemView.Core.I18n;

public static partial class I18n
{
    public const string Domain = VersionInfo.AppId;

    private const int LcMessages = 5;
    private const int LcAll = 6;

    [LibraryImport("libc", EntryPoint = "setlocale", StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint NativeSetLocale(int category, string locale);

    [LibraryImport("libc", EntryPoint = "bindtextdomain", StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint NativeBindTextDomain(string domainName, string dirName);

    [LibraryImport("libc", EntryPoint = "bind_textdomain_codeset", StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint NativeBindTextDomainCodeset(string domainName, string codeset);

    [LibraryImport("libc", EntryPoint = "dgettext", StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint NativeDGettext(string domainName, nint messageId);

    [LibraryImport("libc", EntryPoint = "setenv", StringMarshalling = StringMarshalling.Utf8)]
    private static partial int NativeSetEnv(string name, string value, int overwrite);

    public static void Setup(string? localeDir = null)
    {
        var dir = localeDir ?? DefaultLocaleDir();
        if (NativeSetLocale(LcAll, string.Empty) == 0)
        {
            NativeSetLocale(LcAll, "C");
        }

        if (Environment.GetEnvironmentVariable("SYSTEM_VIEW_LANGUAGE") == "en")
        {
            Environment.SetEnvironmentVariable("LANGUAGE", "en");
            NativeSetEnv("LANGUAGE", "en", 1);
            if (NativeSetLocale(LcMessages, "C.UTF-8") == 0)
            {
                NativeSetLocale(LcMessages, "C");
            }
        }

        NativeBindTextDomain(Domain, dir);
        NativeBindTextDomainCodeset(Domain, "UTF-8");
    }

    public static string DefaultLocaleDir()
    {
        var exeDir = AppContext.BaseDirectory;
        foreach (var candidate in new[]
                 {
                     Path.GetFullPath(Path.Combine(exeDir, "..", "share", "locale")),
                     Path.GetFullPath(Path.Combine(exeDir, "..", "..", "share", "locale")),
                 })
        {
            if (Directory.Exists(candidate))
            {
                return candidate;
            }
        }

        var current = new DirectoryInfo(exeDir);
        while (current is not null)
        {
            var poCandidate = Path.Combine(current.FullName, "po");
            if (File.Exists(Path.Combine(poCandidate, "LINGUAS")))
            {
                return poCandidate;
            }

            current = current.Parent;
        }

        return Path.GetFullPath(Path.Combine(exeDir, "po"));
    }

    public static void BindToolkitDomains()
    {
        var directory = DefaultLocaleDir();
        if (!Directory.Exists(directory))
        {
            return;
        }

        string[] domains = ["gtk40", "libadwaita", "glib20"];
        foreach (var domain in domains)
        {
            var found = Directory.EnumerateDirectories(directory)
                .Any(langDir => File.Exists(Path.Combine(langDir, "LC_MESSAGES", $"{domain}.mo")));
            if (!found)
            {
                continue;
            }

            NativeBindTextDomain(domain, directory);
            NativeBindTextDomainCodeset(domain, "UTF-8");
        }
    }

    public static string Translate(string message)
    {
        var msgPtr = Marshal.StringToCoTaskMemUTF8(message);
        try
        {
            var resPtr = NativeDGettext(Domain, msgPtr);
            if (resPtr == 0 || resPtr == msgPtr)
            {
                return message;
            }

            return Marshal.PtrToStringUTF8(resPtr) ?? message;
        }
        finally
        {
            Marshal.FreeCoTaskMem(msgPtr);
        }
    }

    public static string Translate(string message, params (string Key, object? Value)[] values)
    {
        var translated = Translate(message);
        if (values.Length == 0)
        {
            return translated;
        }

        var result = translated;
        foreach (var (key, value) in values)
        {
            result = result.Replace($"%{{{key}}}", value?.ToString() ?? string.Empty, StringComparison.Ordinal);
        }

        return result;
    }
}

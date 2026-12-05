using System.Diagnostics;
using System.Text;

namespace SystemView.Core.Discovery;

public static class OptionalToolSimulation
{
    public static bool Enabled =>
        Environment.GetEnvironmentVariable("SYSTEM_VIEW_TEST_MISSING_TOOLS") == "1";
}

public sealed record CommandResult(int ExitStatus, string Stdout, string Stderr)
{
    public bool Success => ExitStatus == 0;
}

public static class SubprocessRunner
{
    public static string? FindExecutable(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return null;
        }

        if (name.Contains('/'))
        {
            return IsExecutableFile(name) ? name : null;
        }

        var pathEnv = Environment.GetEnvironmentVariable("PATH");
        if (string.IsNullOrEmpty(pathEnv))
        {
            return null;
        }

        foreach (var dir in pathEnv.Split(':', StringSplitOptions.RemoveEmptyEntries))
        {
            var candidate = Path.Combine(dir, name);
            if (IsExecutableFile(candidate))
            {
                return candidate;
            }
        }

        return null;
    }

    public static bool IsExecutableFile(string path)
    {
        if (!OperatingSystem.IsLinux())
        {
            return false;
        }

        try
        {
            if (!File.Exists(path))
            {
                return false;
            }

            var mode = File.GetUnixFileMode(path);
            return (mode & (UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute)) != 0;
        }
        catch
        {
            return false;
        }
    }

    public static CommandResult Run(
        IReadOnlyList<string> arguments,
        IReadOnlyDictionary<string, string>? environment = null,
        string? stdinData = null,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default,
        string? workingDirectory = null,
        bool mergeStderr = false,
        Action<string>? onStdoutChunk = null)
    {
        if (arguments.Count == 0)
        {
            throw new ArgumentException("At least one argument (executable) is required.", nameof(arguments));
        }

        cancellationToken.ThrowIfCancellationRequested();

        using var cts = timeout.HasValue
            ? CancellationTokenSource.CreateLinkedTokenSource(cancellationToken)
            : null;
        if (cts is not null && timeout.HasValue)
        {
            cts.CancelAfter(timeout.Value);
        }

        var effectiveToken = cts?.Token ?? cancellationToken;
        var startInfo = new ProcessStartInfo
        {
            FileName = arguments[0],
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = stdinData is not null,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };

        if (!string.IsNullOrEmpty(workingDirectory))
        {
            startInfo.WorkingDirectory = workingDirectory;
        }

        for (var i = 1; i < arguments.Count; i++)
        {
            startInfo.ArgumentList.Add(arguments[i]);
        }

        if (environment is not null)
        {
            foreach (var (key, value) in environment)
            {
                startInfo.Environment[key] = value;
            }
        }

        using var process = new Process { StartInfo = startInfo };
        process.Start();

        using var reg = effectiveToken.Register(() =>
        {
            try
            {
                if (!process.HasExited)
                {
                    process.Kill(entireProcessTree: true);
                }
            }
            catch
            {
                // Ignore race when process already exited.
            }
        });

        if (stdinData is not null)
        {
            try
            {
                process.StandardInput.Write(stdinData);
                process.StandardInput.Flush();
            }
            finally
            {
                process.StandardInput.Close();
            }
        }

        var stdoutBuilder = new StringBuilder();
        var stderrBuilder = new StringBuilder();

        Task stdoutTask;
        if (onStdoutChunk is not null)
        {
            stdoutTask = Task.Run(() =>
            {
                var buffer = new char[4096];
                int read;
                while ((read = process.StandardOutput.Read(buffer, 0, buffer.Length)) > 0)
                {
                    var chunk = new string(buffer, 0, read);
                    lock (stdoutBuilder)
                    {
                        stdoutBuilder.Append(chunk);
                    }
                    onStdoutChunk(chunk);
                }
            });
        }
        else
        {
            stdoutTask = Task.Run(() =>
            {
                var text = process.StandardOutput.ReadToEnd();
                lock (stdoutBuilder)
                {
                    stdoutBuilder.Append(text);
                }
            });
        }

        var stderrTask = Task.Run(() =>
        {
            if (mergeStderr && onStdoutChunk is not null)
            {
                var buffer = new char[4096];
                int read;
                while ((read = process.StandardError.Read(buffer, 0, buffer.Length)) > 0)
                {
                    var chunk = new string(buffer, 0, read);
                    lock (stdoutBuilder)
                    {
                        stdoutBuilder.Append(chunk);
                    }
                    onStdoutChunk(chunk);
                }
            }
            else
            {
                var text = process.StandardError.ReadToEnd();
                if (mergeStderr)
                {
                    lock (stdoutBuilder)
                    {
                        stdoutBuilder.Append(text);
                    }
                }
                else
                {
                    stderrBuilder.Append(text);
                }
            }
        });

        try
        {
            process.WaitForExitAsync(effectiveToken).GetAwaiter().GetResult();
            Task.WaitAll(stdoutTask, stderrTask);
            cancellationToken.ThrowIfCancellationRequested();
            if (effectiveToken.IsCancellationRequested)
            {
                return new CommandResult(124, stdoutBuilder.ToString(), stderrBuilder.ToString());
            }
        }
        catch (OperationCanceledException)
        {
            try
            {
                if (!process.HasExited)
                {
                    process.Kill(entireProcessTree: true);
                }
            }
            catch
            {
                // Ignore.
            }

            if (cancellationToken.IsCancellationRequested)
            {
                throw;
            }

            return new CommandResult(124, stdoutBuilder.ToString(), stderrBuilder.ToString());
        }

        return new CommandResult(process.ExitCode, stdoutBuilder.ToString(), stderrBuilder.ToString());
    }
}

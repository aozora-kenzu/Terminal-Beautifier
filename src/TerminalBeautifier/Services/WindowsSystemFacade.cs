using System.Diagnostics;
using System.IO;
using System.Text;
using Microsoft.Win32;
using TerminalBeautifier.Native;

namespace TerminalBeautifier.Services;

public sealed class WindowsSystemFacade : ISystemFacade
{
    public string? GetHkcuString(string subKey, string valueName)
    {
        using var key = Registry.CurrentUser.OpenSubKey(subKey, writable: false);
        return key?.GetValue(valueName, null, RegistryValueOptions.DoNotExpandEnvironmentNames)?.ToString();
    }

    public void SetHkcuString(string subKey, string valueName, string value, bool expandString = false)
    {
        using var key = Registry.CurrentUser.CreateSubKey(subKey, writable: true)
            ?? throw new InvalidOperationException($"Unable to open or create registry key HKCU\\{subKey}");
        key.SetValue(valueName, value, expandString ? RegistryValueKind.ExpandString : RegistryValueKind.String);
    }

    public void DeleteHkcuValue(string subKey, string valueName)
    {
        using var key = Registry.CurrentUser.OpenSubKey(subKey, writable: true);
        if (key is null) return;
        if (key.GetValue(valueName) is not null)
        {
            key.DeleteValue(valueName, throwOnMissingValue: false);
        }
    }

    public bool HkcuValueExists(string subKey, string valueName)
    {
        using var key = Registry.CurrentUser.OpenSubKey(subKey, writable: false);
        return key?.GetValue(valueName) is not null;
    }

    public IReadOnlyDictionary<string, string> GetHkcuValues(string subKey) =>
        ReadValues(Registry.CurrentUser, subKey);

    public IReadOnlyDictionary<string, string> GetHklmValues(string subKey) =>
        ReadValues(Registry.LocalMachine, subKey);

    private static IReadOnlyDictionary<string, string> ReadValues(RegistryKey root, string subKey)
    {
        var dict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        using var key = root.OpenSubKey(subKey, writable: false);
        if (key is null) return dict;

        foreach (var name in key.GetValueNames())
        {
            var val = key.GetValue(name)?.ToString();
            if (val is not null)
            {
                dict[name] = val;
            }
        }
        return dict;
    }

    public void RegisterFontResource(string fontFilePath)
    {
        _ = Win32Interop.AddFontResourceW(fontFilePath);
    }

    public void UnregisterFontResource(string fontFilePath)
    {
        _ = Win32Interop.RemoveFontResourceW(fontFilePath);
    }

    public void BroadcastFontChange()
    {
        _ = Win32Interop.SendMessageTimeoutW(
            Win32Interop.HWND_BROADCAST,
            Win32Interop.WM_FONTCHANGE,
            UIntPtr.Zero,
            null,
            Win32Interop.SMTO_ABORTIFHUNG,
            2000,
            out _);
    }

    public void BroadcastEnvironmentChange()
    {
        _ = Win32Interop.SendMessageTimeoutW(
            Win32Interop.HWND_BROADCAST,
            Win32Interop.WM_SETTINGCHANGE,
            UIntPtr.Zero,
            "Environment",
            Win32Interop.SMTO_ABORTIFHUNG,
            2000,
            out _);
    }

    public string? FindExecutableOnPath(string exeName)
    {
        var pathEnv = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
        foreach (var rawDir in pathEnv.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            // Pangkas tanda kutip yang sering ada di entri PATH Windows (mis. "C:\Program Files\Git\bin")
            var dir = rawDir.Trim().Trim('"');
            if (string.IsNullOrWhiteSpace(dir)) continue;

            try
            {
                var candidate = Path.Combine(dir, exeName);
                if (File.Exists(candidate))
                {
                    return candidate;
                }
            }
            catch (ArgumentException)
            {
                // Lewati entri PATH yang mengandung karakter path tidak valid
            }
        }

        var localApps = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Microsoft", "WindowsApps", exeName);
        if (File.Exists(localApps))
        {
            return localApps;
        }

        if (string.Equals(exeName, "pwsh.exe", StringComparison.OrdinalIgnoreCase))
        {
            var pfPwsh = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "PowerShell", "7", "pwsh.exe");
            if (File.Exists(pfPwsh)) return pfPwsh;
        }

        return null;
    }

    public async Task<CommandResult> RunProcessAsync(
        string fileName,
        string arguments,
        Action<string>? onOutputLine = null,
        CancellationToken cancellationToken = default)
    {
        var psi = new ProcessStartInfo
        {
            FileName = fileName,
            Arguments = arguments,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
            UseShellExecute = false,
            CreateNoWindow = true
        };

        using var process = new Process { StartInfo = psi };
        var stdout = new StringBuilder();
        var stderr = new StringBuilder();
        var stdoutClosed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var stderrClosed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        process.OutputDataReceived += (_, e) =>
        {
            if (e.Data is null)
            {
                stdoutClosed.TrySetResult();
                return;
            }
            lock (stdout) stdout.AppendLine(e.Data);
            onOutputLine?.Invoke(e.Data);
        };
        process.ErrorDataReceived += (_, e) =>
        {
            if (e.Data is null)
            {
                stderrClosed.TrySetResult();
                return;
            }
            lock (stderr) stderr.AppendLine(e.Data);
            onOutputLine?.Invoke(e.Data);
        };

        process.Start();
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();

        try
        {
            await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
            // Tunggu sinyal EOF stdout/stderr agar seluruh baris output selesai dikuras
            await Task.WhenAll(stdoutClosed.Task, stderrClosed.Task).ConfigureAwait(false);
            return new CommandResult(process.ExitCode, stdout.ToString(), stderr.ToString());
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
                // Abaikan error saat menghentikan proses yang sudah selesai
            }
            throw;
        }
    }
}

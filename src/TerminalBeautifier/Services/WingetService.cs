namespace TerminalBeautifier.Services;

public sealed class WingetService
{
    private readonly ISystemFacade _system;

    public WingetService(ISystemFacade system)
    {
        _system = system;
    }

    public bool IsWingetAvailable() =>
        _system.FindExecutableOnPath("winget.exe") is not null;

    public async Task<bool> InstallPackageAsync(
        string packageId,
        string displayName,
        Action<string> log,
        CancellationToken cancellationToken = default)
    {
        var winget = _system.FindExecutableOnPath("winget.exe");
        if (winget is null)
        {
            log($"winget not found; skipping {displayName} installation.");
            return false;
        }

        log($"Installing {displayName} ({packageId}) via winget...");
        var args = $"install --id {packageId} -e --source winget --accept-package-agreements --accept-source-agreements";
        var result = await _system.RunProcessAsync(
            winget,
            args,
            line =>
            {
                if (!string.IsNullOrWhiteSpace(line))
                {
                    log($"[winget] {line.Trim()}");
                }
            },
            cancellationToken).ConfigureAwait(false);

        if (result.ExitCode == 0)
        {
            log($"{displayName} installed successfully via winget.");
            return true;
        }

        log($"Warning: winget for {displayName} exited with code {result.ExitCode}.");
        return false;
    }
}

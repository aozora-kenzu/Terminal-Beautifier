namespace TerminalBeautifier.Services;

public sealed class EnvironmentPathService
{
    private const string EnvironmentSubKey = @"Environment";

    private readonly ISystemFacade _system;

    public EnvironmentPathService(ISystemFacade system)
    {
        _system = system;
    }

    public bool EnsureUserPathContains(string directoryPath)
    {
        var normalizedTarget = NormalizeDir(directoryPath);
        var current = _system.GetHkcuString(EnvironmentSubKey, "Path") ?? string.Empty;

        var parts = current
            .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ToList();

        if (parts.Any(p => string.Equals(NormalizeDir(p), normalizedTarget, StringComparison.OrdinalIgnoreCase)))
        {
            return false;
        }

        parts.Add(directoryPath);
        var updated = string.Join(';', parts);
        _system.SetHkcuString(EnvironmentSubKey, "Path", updated, expandString: true);
        _system.BroadcastEnvironmentChange();
        return true;
    }

    public bool RemoveFromUserPath(string directoryPath)
    {
        var normalizedTarget = NormalizeDir(directoryPath);
        var current = _system.GetHkcuString(EnvironmentSubKey, "Path");
        if (string.IsNullOrEmpty(current)) return false;

        var parts = current
            .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ToList();

        var filtered = parts
            .Where(p => !string.Equals(NormalizeDir(p), normalizedTarget, StringComparison.OrdinalIgnoreCase))
            .ToList();

        if (filtered.Count == parts.Count) return false;

        if (filtered.Count == 0)
        {
            _system.DeleteHkcuValue(EnvironmentSubKey, "Path");
        }
        else
        {
            _system.SetHkcuString(EnvironmentSubKey, "Path", string.Join(';', filtered), expandString: true);
        }

        _system.BroadcastEnvironmentChange();
        return true;
    }

    private static string NormalizeDir(string path) =>
        path.Trim().TrimEnd('\\', '/');
}

using System.Diagnostics;

namespace TerminalBeautifier.Services;

public sealed record CommandResult(int ExitCode, string StandardOutput, string StandardError);

public interface ISystemFacade
{
    string? GetHkcuString(string subKey, string valueName);
    void SetHkcuString(string subKey, string valueName, string value, bool expandString = false);
    void DeleteHkcuValue(string subKey, string valueName);
    IReadOnlyDictionary<string, string> GetHkcuValues(string subKey);
    IReadOnlyDictionary<string, string> GetHklmValues(string subKey);
    bool HkcuValueExists(string subKey, string valueName);

    void RegisterFontResource(string fontFilePath);
    void UnregisterFontResource(string fontFilePath);
    void BroadcastFontChange();
    void BroadcastEnvironmentChange();

    string? FindExecutableOnPath(string exeName);
    Task<CommandResult> RunProcessAsync(
        string fileName,
        string arguments,
        Action<string>? onOutputLine = null,
        CancellationToken cancellationToken = default);
}

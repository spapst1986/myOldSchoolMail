using MyOldschoolMail.Core;
using Velopack;
using Velopack.Sources;

namespace MyOldschoolMail.App;

/// <summary>Sucht neue Versionen bei den GitHub-Releases. Geladen und eingespielt wird erst auf Knopfdruck.</summary>
public sealed class Updater
{
    /// <summary>Zum Ausprobieren: ein Ordner mit den Dateien aus tools/release.sh statt GitHub.</summary>
    private readonly string? _folder = Environment.GetEnvironmentVariable("MOSM_UPDATES");
    private readonly UpdateManager _manager;
    private UpdateInfo? _update;

    public Updater() => _manager = new UpdateManager(_folder is { Length: > 0 }
        ? new SimpleFileSource(new(_folder)) : new GithubSource(BugReport.Repository, null, false));

    /// <returns>Die neue Versionsnummer oder null.</returns>
    public async Task<string?> FindAsync()
    {
        // Ohne Installation, z. B. aus Visual Studio gestartet, gibt es nichts zu ersetzen.
        if (!_manager.IsInstalled)
            return null;
        try
        {
            _update = await _manager.CheckForUpdatesAsync();
            return _update?.TargetFullRelease.Version.ToString();
        }
        catch (Exception)
        {
            // Kein Internet oder GitHub nicht erreichbar: nicht stören, der nächste Start versucht es wieder.
            return null;
        }
    }

    public Task DownloadAsync(Action<int> progress) => _manager.DownloadUpdatesAsync(_update!, progress);

    public void ApplyAfterExit(string[] args) => _manager.WaitExitThenApplyUpdates(_update!.TargetFullRelease, silent: false, restart: true, restartArgs: args);
}

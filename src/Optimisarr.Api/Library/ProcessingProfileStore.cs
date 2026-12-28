using System.Text.Json;
using Optimisarr.Core.Queue;
using Optimisarr.Core.Domain;

namespace Optimisarr.Api.Library;

// Templates are copied into a library draft. Never share paths, automation, replacement
// permissions, credentials or verification exceptions between libraries.
internal sealed record ProcessingProfile(string Name, string Preset, string? Container,
    long? MinimumBytes, string? AudioLanguages, string? SubtitleLanguages);

internal sealed class ProcessingProfileStore(string directory)
{
    private readonly string _path = Path.Combine(directory, "processing-profiles.json");
    private readonly SemaphoreSlim _writer = new(1, 1);

    public async Task<ProcessingProfile[]> ListAsync(CancellationToken token)
    {
        if (!File.Exists(_path)) return [];
        await using var input = new FileStream(_path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
        return await JsonSerializer.DeserializeAsync<ProcessingProfile[]>(input, cancellationToken: token)
            ?? throw new InvalidDataException("Expected an array of processing profiles.");
    }

    public Task<bool> SaveAsync(ProcessingProfile profile, CancellationToken token)
    {
        if (string.IsNullOrWhiteSpace(profile.Name) || profile.Name.Length > 80 ||
            !Enum.GetNames<RuleProfile>().Contains(profile.Preset) || profile.Preset == nameof(RuleProfile.ScanOnly) ||
            profile.Container is not (null or "source" or "mp4" or "mkv") ||
            profile.MinimumBytes is < 0 ||
            !TrackLanguages.TryNormaliseLanguageList(profile.AudioLanguages, out var audio) ||
            !TrackLanguages.TryNormaliseLanguageList(profile.SubtitleLanguages, out var subtitles))
            return Task.FromResult(false);

        return UpdateAsync(profile.Name.Trim(), profile with
        {
            Name = profile.Name.Trim(), AudioLanguages = audio, SubtitleLanguages = subtitles,
        }, token);
    }

    public Task<bool> RemoveAsync(string name, CancellationToken token) => UpdateAsync(name, null, token);

    private async Task<bool> UpdateAsync(string name, ProcessingProfile? value, CancellationToken token)
    {
        await _writer.WaitAsync(token);
        try
        {
            var profiles = (await ListAsync(token)).ToList();
            profiles.RemoveAll(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));
            if (value is not null) profiles.Add(value);
            var temp = _path + ".tmp";
            await File.WriteAllTextAsync(temp, JsonSerializer.Serialize(profiles), token);
            File.Move(temp, _path, overwrite: true);
            return true;
        }
        finally
        {
            _writer.Release();
        }
    }
}

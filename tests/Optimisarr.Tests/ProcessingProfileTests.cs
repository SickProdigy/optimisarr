using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Optimisarr.Api.Library;

namespace Optimisarr.Tests;

public sealed class ProcessingProfileTests
{
    private sealed class TemporaryDirectory : IDisposable
    {
        public string Path { get; } = Directory.CreateTempSubdirectory().FullName;
        public void Dispose() => Directory.Delete(Path, recursive: true);
    }

    [Fact]
    public async Task Profiles_survive_restart_and_can_be_revised_and_removed()
    {
        using var directory = new TemporaryDirectory();
        var store = new ProcessingProfileStore(directory.Path);
        var profile = new ProcessingProfile("Movies", "RemuxCleanup", "mkv", null, null, null);
        Assert.True(await store.SaveAsync(profile, default));
        Assert.True(await store.SaveAsync(profile with { Container = "mp4" }, default));
        store = new ProcessingProfileStore(directory.Path);
        Assert.Equal("mp4", Assert.Single(await store.ListAsync(default)).Container);
        Assert.False(await store.SaveAsync(profile with { Preset = "Unknown" }, default));
        Assert.False(await store.SaveAsync(profile with { AudioLanguages = "invalid" }, default));
        await store.RemoveAsync(profile.Name, default);
        Assert.Empty(await store.ListAsync(default));
    }
}

[Collection(TokenedApiCollection.Name)]
public sealed class ProcessingProfileEndpointTests(AdminTokenAuthEndpointTests.TokenedApi api)
{
    [Fact]
    public async Task A_library_without_a_profile_scans_before_a_remux_profile_is_assigned()
    {
        using var client = api.CreateClient();
        client.DefaultRequestHeaders.Authorization = new("Bearer", AdminTokenAuthEndpointTests.TokenedApi.Token);
        var path = Directory.CreateDirectory(Path.Combine(api.LibraryDirectory, Guid.NewGuid().ToString("N"))).FullName;
        var file = Path.Combine(path, "trial.mp4");
        await File.WriteAllTextAsync(file, "inventory test");
        File.SetLastWriteTimeUtc(file, DateTime.UtcNow.AddDays(-1));
        using var created = await client.PostAsJsonAsync("/api/libraries", new { name = "Trial", path, mediaType = "Film" });
        created.EnsureSuccessStatusCode();
        var library = JsonNode.Parse(await created.Content.ReadAsStringAsync())!;
        var id = library["id"]!.GetValue<int>();
        try
        {
            Assert.Equal("ScanOnly", library["ruleProfile"]!.GetValue<string>());
            Assert.False(library["autoEnqueueEnabled"]!.GetValue<bool>());
            Assert.False(library["autoReplace"]!.GetValue<bool>());
            using var scan = await client.PostAsync($"/api/libraries/{id}/scan", null);
            scan.EnsureSuccessStatusCode();
            Assert.Equal(1, JsonNode.Parse(await scan.Content.ReadAsStringAsync())!["discovered"]!.GetValue<int>());
            using var assigned = await client.PutAsJsonAsync($"/api/libraries/{id}",
                new { name = "Trial", path, mediaType = "Film", ruleProfile = "RemuxCleanup" });
            assigned.EnsureSuccessStatusCode();
            Assert.Equal("RemuxCleanup", JsonNode.Parse(await assigned.Content.ReadAsStringAsync())!["ruleProfile"]!.GetValue<string>());
        }
        finally { await client.DeleteAsync($"/api/libraries/{id}"); }
    }
}

using Hostpanel.Sdk.Plugins.Store;

namespace Innovayse.Hostpanel.Plugins.Mollie.Tests.Support;

/// <summary>A stand-in for the host's plugin store: it keeps values in memory so a test can read what was
/// kept.</summary>
internal sealed class FakePluginStore : IPluginStore
{
    /// <summary>Gets the values written so far, by key.</summary>
    public Dictionary<string, string> Values { get; } = new();

    /// <inheritdoc/>
    public Task<string?> GetAsync(string key, CancellationToken ct)
    {
        return Task.FromResult(Values.TryGetValue(key, out var value) ? value : null);
    }

    /// <inheritdoc/>
    public Task SetAsync(string key, string value, CancellationToken ct)
    {
        Values[key] = value;
        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public Task<bool> RemoveAsync(string key, CancellationToken ct)
    {
        return Task.FromResult(Values.Remove(key));
    }
}

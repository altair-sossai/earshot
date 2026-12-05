using Earshot.Core.Details;
using Earshot.Core.Platform;

namespace Earshot.Tests.Support;

/// <summary>A vault of its own in the Credential Manager, emptied at the end.</summary>
internal sealed class TestVault : IDisposable
{
    public ApiKeyVault Vault { get; } = new("EarshotTests." + Guid.NewGuid().ToString("N")[..12]);

    public void Dispose()
    {
        foreach (var provider in ApiCatalog.Providers)
        {
            Vault.Remove(provider.Id);
        }
    }
}

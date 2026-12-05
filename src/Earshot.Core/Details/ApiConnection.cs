using Earshot.Core.Platform;

namespace Earshot.Core.Details;

/// <summary>
/// Tests only: where the API key is read (<see cref="Vault"/>, instead of Earshot's entry in the Windows vault) and where
/// the requests go (<see cref="TestServer"/>, a fake provider on this computer, instead of the provider). The default
/// is what Earshot itself uses.
/// </summary>
internal sealed record ApiConnection(ApiKeyVault? Vault = null, Uri? TestServer = null)
{
    public static readonly ApiConnection Default = new();
}

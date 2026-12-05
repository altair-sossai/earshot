using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using Earshot.Core.Configuration;

namespace Earshot.Core.Platform;

/// <summary>
/// The AI providers' API keys, kept in the Windows Credential Manager (what Windows recommends for desktop apps):
/// encrypted by Windows with the user's logon (DPAPI), on this computer only, and never in Earshot's files. Each
/// provider has one entry, "Earshot/&lt;provider&gt;" (with a suffix for a copy run with its own EARSHOT_HOME, so a test
/// copy never sees the real keys). The user can see or delete them in Control Panel → Credential Manager.
/// </summary>
/// <remarks>
/// A key is read only when a request is about to be sent and is never logged, shown in full or written elsewhere.
/// Like any desktop secret store, it does not protect a key from a malicious program already running as the same user.
/// </remarks>
public sealed class ApiKeyVault
{
    /// <summary>Longest key accepted (providers' keys are about 40 to 200 characters).</summary>
    public const int MaxKeyLength = 512;

    private const uint CredTypeGeneric = 1;
    private const uint CredPersistLocalMachine = 2; // this computer only: never roams to other computers with the profile
    private const int ErrorNotFound = 1168;

    private readonly string _prefix;

    /// <summary>The vault of this Earshot (a copy with its own EARSHOT_HOME has its own).</summary>
    public ApiKeyVault()
        : this(EarshotPaths.InstanceName("Earshot"))
    {
    }

    /// <summary>A vault whose entries start with <paramref name="prefix"/> (tests use their own).</summary>
    public ApiKeyVault(string prefix) => _prefix = prefix;

    /// <summary>Name of the provider's entry in the Credential Manager.</summary>
    public string TargetOf(string provider) => $"{_prefix}/{provider}";

    /// <summary>Stores (or replaces) the provider's key. Throws <see cref="ArgumentException"/> when it does not look like a key.</summary>
    public void Save(string provider, string key)
    {
        key = key.Trim();
        if (Problem(key) is { } problem)
        {
            throw new ArgumentException(problem, nameof(key));
        }

        var blob = Encoding.UTF8.GetBytes(key);
        var handle = GCHandle.Alloc(blob, GCHandleType.Pinned);
        try
        {
            var credential = new Credential
            {
                Type = CredTypeGeneric,
                TargetName = TargetOf(provider),
                Comment = "Earshot: API key used to write meeting details",
                CredentialBlobSize = (uint)blob.Length,
                CredentialBlob = handle.AddrOfPinnedObject(),
                Persist = CredPersistLocalMachine,
                UserName = provider,
            };
            if (!CredWriteW(ref credential, 0))
            {
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Windows could not save the key in the Credential Manager.");
            }
        }
        finally
        {
            CryptographicOperations.ZeroMemory(blob);
            handle.Free();
        }
    }

    /// <summary>The provider's key, or null when there is none.</summary>
    public string? Read(string provider)
    {
        if (!CredReadW(TargetOf(provider), CredTypeGeneric, 0, out var pointer))
        {
            var error = Marshal.GetLastWin32Error();
            return error == ErrorNotFound ? null : throw new Win32Exception(error, "Windows could not read the key from the Credential Manager.");
        }

        try
        {
            var credential = Marshal.PtrToStructure<Credential>(pointer);
            if (credential.CredentialBlobSize == 0 || credential.CredentialBlob == 0)
            {
                return null;
            }

            var blob = new byte[credential.CredentialBlobSize];
            Marshal.Copy(credential.CredentialBlob, blob, 0, blob.Length);
            try
            {
                return Encoding.UTF8.GetString(blob);
            }
            finally
            {
                CryptographicOperations.ZeroMemory(blob);
            }
        }
        finally
        {
            CredFree(pointer);
        }
    }

    public bool Has(string provider) => Read(provider) is not null;

    /// <summary>The end of the provider's key ("…x9F2"), to recognize it without showing it; null when there is none.</summary>
    public string? Hint(string provider) => Read(provider) is { Length: > 4 } key ? "…" + key[^4..] : null;

    /// <summary>Like <see cref="Hint"/>, but null also when the Credential Manager could not be read (for what only shows the key's state).</summary>
    public string? TryHint(string provider)
    {
        try
        {
            return Hint(provider);
        }
        catch (Win32Exception)
        {
            return null;
        }
    }

    /// <summary>Deletes the provider's key. False when there was none.</summary>
    public bool Remove(string provider)
    {
        if (CredDeleteW(TargetOf(provider), CredTypeGeneric, 0))
        {
            return true;
        }

        var error = Marshal.GetLastWin32Error();
        return error == ErrorNotFound ? false : throw new Win32Exception(error, "Windows could not delete the key from the Credential Manager.");
    }

    /// <summary>Why <paramref name="key"/> cannot be an API key, or null when it can.</summary>
    public static string? Problem(string key) => key switch
    {
        { Length: 0 } => "The key is empty.",
        { Length: > MaxKeyLength } => "The key is too long.",
        _ when key.Any(c => char.IsWhiteSpace(c) || char.IsControl(c) || c > '~') => "The key has spaces or characters that keys do not have.",
        { Length: < 16 } => "The key is too short.",
        _ => null,
    };

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct Credential
    {
        public uint Flags;
        public uint Type;
        public string TargetName;
        public string? Comment;
        public long LastWritten;
        public uint CredentialBlobSize;
        public nint CredentialBlob;
        public uint Persist;
        public uint AttributeCount;
        public nint Attributes;
        public string? TargetAlias;
        public string? UserName;
    }

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CredWriteW(ref Credential credential, uint flags);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CredReadW(string target, uint type, uint flags, out nint credential);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CredDeleteW(string target, uint type, uint flags);

    [DllImport("advapi32.dll")]
    private static extern void CredFree(nint buffer);
}

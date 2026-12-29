using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using Onyx.Core;

namespace Onyx.App;

/// <summary>
/// API keys, one per server, in %AppData%\Onyx\keys.bin. Windows encrypts the file for this user on this PC, so a copy of it is
/// useless elsewhere. A key is never in the settings, the log or an error text.
/// </summary>
internal sealed class Secrets : ISecretStore
{
    public static readonly ISecretStore Store = new Secrets();

    private static string File => Path.Combine(Settings.Folder, "keys.bin");

    private static Dictionary<string, string> Read()
    {
        if (!System.IO.File.Exists(File)) return new();
        try { return JsonSerializer.Deserialize<Dictionary<string, string>>(ProtectedData.Unprotect(System.IO.File.ReadAllBytes(File), null, DataProtectionScope.CurrentUser)) ?? new(); }
        // From another PC or damaged: nothing in it can be used any more. Only the kind of error is logged, since its text could quote a key.
        catch (Exception e) when (e is CryptographicException or JsonException) { AppLog.Info("keys", "the file cannot be read: " + e.GetType().Name); return new(); }
    }

    private static void Change(Action<Dictionary<string, string>> change)
    {
        try
        {
            var keys = Read();
            change(keys);
            Directory.CreateDirectory(Settings.Folder);
            var temp = File + ".tmp";
            System.IO.File.WriteAllBytes(temp, ProtectedData.Protect(JsonSerializer.SerializeToUtf8Bytes(keys), null, DataProtectionScope.CurrentUser));
            System.IO.File.Move(temp, File, true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or CryptographicException) { Native.Log("save keys", e); throw new OnyxError("The key could not be saved."); }
    }

    public string? Get(string server)
    {
        try { return Read().GetValueOrDefault(server); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Native.Log("read keys", e); return null; }
    }

    public void Set(string server, string secret) => Change(keys => keys[server] = secret.Trim());
    public void Delete(string server) => Change(keys => keys.Remove(server));
}

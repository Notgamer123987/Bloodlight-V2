using System.Diagnostics;
using System.Text.Json;

namespace Bloodlight.Networking;

public enum RemoteProtocol { Ssh, Rdp }

public sealed record RemoteProfile(string Id, string Name, RemoteProtocol Protocol, string Host, int Port, string Username);

/// <summary>
/// Manages SSH (OpenSSH) and RDP (mstsc.exe) profiles.
/// Credentials stay in Windows Credential Manager / SSH agent rather than plain text.
/// </summary>
public sealed class RemoteConnectionManager
{
    public List<RemoteProfile> Profiles { get; } = new();

    public void Load(string path)
    {
        try
        {
            if (!File.Exists(path)) return;
            var items = JsonSerializer.Deserialize<List<RemoteProfile>>(File.ReadAllText(path));
            if (items is not null)
            {
                Profiles.Clear();
                Profiles.AddRange(items);
            }
        }
        catch { }
    }

    public void Save(string path)
    {
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        File.WriteAllText(path, JsonSerializer.Serialize(Profiles, new JsonSerializerOptions { WriteIndented = true }));
    }

    public void Connect(RemoteProfile profile)
    {
        if (profile.Protocol == RemoteProtocol.Ssh)
        {
            var target = string.IsNullOrWhiteSpace(profile.Username) ? profile.Host : $"{profile.Username}@{profile.Host}";
            var args = $"-p {profile.Port} {target}";
            Process.Start(new ProcessStartInfo("ssh.exe", args) { UseShellExecute = true });
        }
        else
        {
            var args = $"/v:{profile.Host}:{profile.Port}";
            Process.Start(new ProcessStartInfo("mstsc.exe", args) { UseShellExecute = true });
        }
    }
}

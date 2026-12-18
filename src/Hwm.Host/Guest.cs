using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using Renci.SshNet;
using Renci.SshNet.Common;

namespace Hwm.Host;

public sealed record Pairing(string Address, string Fingerprint, string Enrollment, int TargetMiB, int CpuPercent, int Port = 22);

public sealed record GuestSample(string Enrollment, Guid Boot, int TotalMiB, int AvailableMiB,
    string CpuMax, string MemoryHigh, string Mode)
{
    public bool Matches(Pairing expected, bool server)
    {
        if (expected.Enrollment != Enrollment || !Guid.TryParseExact(Enrollment, "N", out _) ||
            Boot == Guid.Empty || TotalMiB <= 0 || AvailableMiB < 0 || AvailableMiB > TotalMiB ||
            Mode != (server ? "server" : "desktop")) return false;

        var cpu = CpuMax?.Split(' ');
        if (cpu is not [var quota, var period] || !int.TryParse(period, out var interval) || interval <= 0)
            return false;

        bool validCpu = server && quota == "max" ||
            long.TryParse(quota, out var micros) && micros > 0 &&
            (server || micros <= (long)expected.CpuPercent * interval / 100);
        bool validMemory = server && MemoryHigh == "max" ||
            long.TryParse(MemoryHigh, out var high) && high > 0 &&
            (server || high <= expected.TargetMiB * 1024L * 1024);
        return validCpu && validMemory;
    }
}

public static class Guest
{
    private static void RequireEd25519(SshClient client)
    {
        var algorithms = client.ConnectionInfo.HostKeyAlgorithms;
        foreach (var algorithm in algorithms.Keys.Where(k => k != "ssh-ed25519").ToArray())
            algorithms.Remove(algorithm);
    }

    private static string Fingerprint(byte[] key) =>
        "SHA256:" + Convert.ToBase64String(SHA256.HashData(key)).TrimEnd('=');

    // Some Windows ssh-keyscan builds cannot negotiate with recent OpenSSH servers.
    // Stop at key exchange. The administrator login happens separately in OpenSSH.
    public static async Task<string> PinAsync(IPAddress address, int port, string fingerprint)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(12));
        using var auth = new NoneAuthenticationMethod("hwm-guest");
        using var client = new SshClient(new ConnectionInfo(address.ToString(), port, auth.Username, auth));
        RequireEd25519(client);
        byte[]? key = null;
        client.HostKeyReceived += (_, e) =>
        {
            key = e.HostKey;
            e.CanTrust = false;
        };
        try { await client.ConnectAsync(timeout.Token); }
        catch (SshConnectionException) when (key is not null) { }
        if (key is null) throw new InvalidDataException();
        if (Fingerprint(key) != fingerprint) throw new CryptographicException();
        var host = port == 22 ? address.ToString() : $"[{address}]:{port}";
        return $"{host} ssh-ed25519 {Convert.ToBase64String(key)}";
    }

    public static async Task<GuestSample> ApplyAsync(string folder, bool server, CancellationToken cancellation)
    {
        var config = JsonSerializer.Deserialize<Pairing>(File.ReadAllText(Path.Join(folder, "guest.json")))
            ?? throw new InvalidDataException();
        var address = IPAddress.Parse(config.Address);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        timeout.CancelAfter(TimeSpan.FromSeconds(12));
        using var key = new PrivateKeyFile(Path.Join(folder, "operator"));
        using var client = new SshClient(address.ToString(), config.Port, "hwm-guest", key);
        RequireEd25519(client);
        client.HostKeyReceived += (_, e) => e.CanTrust = config.Fingerprint == Fingerprint(e.HostKey);

        await client.ConnectAsync(timeout.Token);
        // A policy change may wait for systemd to reload units for up to 25s.
        // Keep the shorter connection deadline for unreachable guests.
        timeout.CancelAfter(TimeSpan.FromSeconds(35));
        using var command = client.CreateCommand(server ? "server" : "desktop");
        await command.ExecuteAsync(timeout.Token);
        if (command.ExitStatus != 0 || command.Result.Length > 4096) throw new InvalidDataException();
        var sample = JsonSerializer.Deserialize<GuestSample>(command.Result);
        if (sample?.Matches(config, server) != true) throw new InvalidDataException();
        return sample;
    }
}

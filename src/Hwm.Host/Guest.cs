using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using Renci.SshNet;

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
    public static async Task<GuestSample> ApplyAsync(string folder, bool server, CancellationToken cancellation)
    {
        var config = JsonSerializer.Deserialize<Pairing>(File.ReadAllText(Path.Join(folder, "guest.json")))
            ?? throw new InvalidDataException();
        var address = IPAddress.Parse(config.Address);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        timeout.CancelAfter(TimeSpan.FromSeconds(12));
        using var key = new PrivateKeyFile(Path.Join(folder, "operator"));
        using var client = new SshClient(address.ToString(), config.Port, "hwm-guest", key);
        var algorithms = client.ConnectionInfo.HostKeyAlgorithms;
        foreach (var algorithm in algorithms.Keys.Where(k => k != "ssh-ed25519").ToArray())
            algorithms.Remove(algorithm);
        client.HostKeyReceived += (_, e) =>
        {
            var digest = Convert.ToBase64String(SHA256.HashData(e.HostKey)).TrimEnd('=');
            e.CanTrust = config.Fingerprint == "SHA256:" + digest;
        };

        await client.ConnectAsync(timeout.Token);
        using var command = client.CreateCommand(server ? "server" : "desktop");
        await command.ExecuteAsync(timeout.Token);
        if (command.ExitStatus != 0 || command.Result.Length > 4096) throw new InvalidDataException();
        var sample = JsonSerializer.Deserialize<GuestSample>(command.Result);
        if (sample?.Matches(config, server) != true) throw new InvalidDataException();
        return sample;
    }
}

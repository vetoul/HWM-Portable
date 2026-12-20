using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Hwm;

internal record InstallImage(string Id, string Label, long Bytes);
internal record MemoryPlan(int TargetGiB, int MaximumGiB, int LargestGiB, int StartupGiB);
internal record LinuxInventory(MemoryPlan? Plan, string[] Switches, LinuxVm[] Guests, bool Service);
internal record LinuxVm(Guid Id, string Name, string State, bool Managed, int? Target,
    int Maximum, int Assigned, string Startup, int Cpu)
{
    public string Summary => $"{Name}  ·  {State}  ·  {Id}";
    public string Budget => $"{Assigned:N0} MiB assigned  ·  {Maximum:N0} MiB maximum";
    public string Policy => $"Signed in    {Target} GiB target  ·  {Cpu}% CPU     /     Startup    {Startup}";
}

internal record VmCreation(string Name, string Folder, string Switch, string Image, string Iso,
    string Digest, int Maximum, int Target, int Disk)
{
    public string Action => "Create";

    public string? Problem(MemoryPlan? plan, InstallImage? image, ulong? available)
    {
        if (plan == null) return "Check installed memory. Creating a guest requires at least 8 GiB.";
        if (image == null || image.Id != Image) return "Choose an installer.";
        if (Maximum < 4 || Maximum > plan.LargestGiB) return $"Choose a maximum from 4 to {plan.LargestGiB} GiB.";
        if (Target < 1 || Target >= Maximum) return "Use a service target of at least 1 GiB, below the maximum.";
        if (Disk is < 24 or > 2048) return "Choose a disk size from 24 to 2,048 GiB.";
        if (available == null) return "Choose an existing folder on a local drive.";
        ulong bytes = ((ulong)(Disk + Maximum + 2) << 30) + (Iso == "" ? (ulong)image.Bytes : 0);
        if (available < bytes)
            return $"Needs {Math.Ceiling(bytes / (double)(1L << 30))} GiB free. Choose a larger drive or reduce the disk size.";
        if (!Regex.IsMatch(Name, @"\A[a-zA-Z0-9][a-zA-Z0-9_-]{0,47}\z"))
            return "Start the VM name with a letter or number. Use up to 48 letters, digits, underscores or dashes.";
        if (Switch == "") return "Choose a virtual switch.";
        if (Image == "custom" && (Iso == "" || Digest == "")) return "Choose a custom ISO and check its SHA-256 digest.";
        return null;
    }
}

internal record VmResult(Guid Id, string Name);

// Keep the privileged operations in the same Hyper-V functions as the terminal wizard.
// Pass data separately from the script arguments, including paths with spaces and quotes.
internal static class LinuxSetup
{
    private static ProcessStartInfo StartInfo(bool pair)
    {
        var shell = Path.Join(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe");
        // Windows clients default to Restricted even when no scope has a policy.
        // Respect explicit policies and keep the downloaded-file check in place.
        const string launch = """
            $ErrorActionPreference = 'Stop'
            if (-not (Get-ExecutionPolicy -List | Where-Object ExecutionPolicy -ne Undefined)) {
                Set-ExecutionPolicy RemoteSigned -Scope Process -Force
            }
            & $env:HWM_SETUP_SCRIPT
            """;
        var start = new ProcessStartInfo(shell)
        {
            UseShellExecute = false, CreateNoWindow = !pair,
            ArgumentList = { "-NoProfile", "-Command", pair ? launch + " -Pair" : launch }
        };
        // PowerShell 7 can pass incompatible modules to the Windows PowerShell child.
        start.Environment["PSModulePath"] = Path.Join(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\Modules");
        start.Environment["HWM_SETUP_SCRIPT"] = Path.Join(AppContext.BaseDirectory, "LinuxAction.ps1");
        return start;
    }

    public static async Task<T> RunAsync<T>(object request)
    {
        var start = StartInfo(false);
        start.RedirectStandardInput = start.RedirectStandardOutput = start.RedirectStandardError = true;
        start.StandardInputEncoding = start.StandardOutputEncoding = new UTF8Encoding(false);
        using var child = Process.Start(start) ?? throw new IOException();
        var output = child.StandardOutput.ReadToEndAsync();
        var errors = child.StandardError.BaseStream.CopyToAsync(Stream.Null);
        await child.StandardInput.WriteAsync(JsonSerializer.Serialize(request));
        child.StandardInput.Close();
        await child.WaitForExitAsync();
        await errors;
        var json = await output;
        if (string.IsNullOrWhiteSpace(json))
            throw new InvalidDataException("PowerShell could not start setup. Check script policy and extract the entire verified, unblocked ZIP.");
        if (child.ExitCode != 0)
        {
            using var reply = JsonDocument.Parse(json);
            throw new InvalidDataException(reply.RootElement.GetProperty("Error").GetString());
        }
        return JsonSerializer.Deserialize<T>(json) ?? throw new InvalidDataException("Setup returned no data.");
    }

    public static async Task PairAsync(object details)
    {
        var start = StartInfo(true);
        start.Environment["HWM_PAIR_REQUEST"] = JsonSerializer.Serialize(details);
        using var child = Process.Start(start) ?? throw new IOException();
        await child.WaitForExitAsync();
        if (child.ExitCode != 0)
            throw new InvalidDataException("Verification did not finish. Check the console message and refresh before retrying.");
    }
}

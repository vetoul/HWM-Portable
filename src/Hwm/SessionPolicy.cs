using System.Diagnostics;

namespace Hwm;

// A lock or a disconnected desktop still belongs to a signed-in user.
internal sealed class SessionPolicy
{
    private long? emptySince;

    public bool ShouldUseServer(bool? signedIn, long now)
    {
        if (signedIn != false) emptySince = null;
        else emptySince ??= now;
        return emptySince.HasValue && now - emptySince >= 15000;
    }

    public static bool? IsSignedIn()
    {
        // LocalService can see process names without inspecting other users' tokens.
        // Keep any standard Windows desktop in the protected state across explorer restarts.
        var processes = Process.GetProcesses();
        try
        {
            bool logon = false;
            foreach (var process in processes)
            {
                if (process.SessionId == 0) continue;
                if (process.ProcessName is "sihost" or "explorer" or "userinit") return true;
                if (process.ProcessName == "winlogon") logon = true;
            }
            return logon ? false : null;
        }
        catch (Exception) { return null; }
        finally
        {
            foreach (var process in processes) process.Dispose();
        }
    }
}

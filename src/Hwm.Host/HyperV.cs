namespace Hwm.Host;

public enum HyperVStatus
{
    Unknown,
    Unsupported,
    FirmwareDisabled,
    NotInstalled,
    ToolsMissing,
    HypervisorInactive,
    ManagementStopped,
    Ready
}

public sealed record HyperV
{
    public bool? HypervisorRunning { get; init; }
    public bool? CpuSupported { get; init; }
    public bool? FirmwareEnabled { get; init; }
    public bool? DataExecutionPrevention { get; init; }
    public bool? PlatformEnabled { get; init; }
    public bool? PowerShellEnabled { get; init; }
    public bool? ManagementRunning { get; init; }

    public HyperVStatus Status
    {
        get
        {
            // An active hypervisor can mask CPU flags. Windows security features
            // can also start a hypervisor without installing the Hyper-V role.
            if (HypervisorRunning is false)
            {
                if (CpuSupported is false || DataExecutionPrevention is false)
                    return HyperVStatus.Unsupported;
                if (FirmwareEnabled is false)
                    return HyperVStatus.FirmwareDisabled;
            }

            if (PlatformEnabled is false) return HyperVStatus.NotInstalled;
            if (PlatformEnabled is null) return HyperVStatus.Unknown;
            if (PowerShellEnabled is false) return HyperVStatus.ToolsMissing;
            if (HypervisorRunning is false) return HyperVStatus.HypervisorInactive;
            if (ManagementRunning is false) return HyperVStatus.ManagementStopped;
            return HypervisorRunning is true && ManagementRunning is true && PowerShellEnabled is true
                ? HyperVStatus.Ready : HyperVStatus.Unknown;
        }
    }

    public string Guidance => Status switch
    {
        HyperVStatus.Unsupported => "Check CPU support for SLAT, virtualization extensions and data execution prevention.",
        HyperVStatus.FirmwareDisabled => "Enable virtualization in UEFI or BIOS, restart Windows and check again.",
        HyperVStatus.NotInstalled => "In Windows Features, select Hyper-V with its platform and management tools. Restart when prompted, then check again.",
        HyperVStatus.ToolsMissing => "In Windows Features, enable the Hyper-V Module for Windows PowerShell under Management Tools.",
        HyperVStatus.HypervisorInactive => "The platform is installed but the hypervisor is inactive. Restart Windows and check the hypervisor startup setting.",
        HyperVStatus.ManagementStopped => "Start Hyper-V Virtual Machine Management in Services, then check again.",
        HyperVStatus.Ready => "The hypervisor and VM management service are running. The PowerShell module is enabled.",
        _ => "Windows could not confirm the required features. Check your Windows edition and access to Windows Management Instrumentation."
    };
}

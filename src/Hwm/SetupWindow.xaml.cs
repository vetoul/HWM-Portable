using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Media;
using Hwm.Host;
using Microsoft.Win32;

namespace Hwm;

public partial class SetupWindow : Window
{
    private string? folder;

    public SetupWindow()
    {
        InitializeComponent();
        Loaded += async (_, _) => await RefreshAsync();
    }

    private static string Size(double? bytes) => bytes.HasValue
        ? $"{bytes.Value / (1L << 30):N1} GiB" : "Unavailable";

    private async void RefreshClick(object sender, RoutedEventArgs e) => await RefreshAsync();

    private async Task RefreshAsync()
    {
        LinuxButton.IsEnabled = false;
        RefreshButton.IsEnabled = ChooseButton.IsEnabled = false;
        RefreshButton.Content = "Checking…";
        try
        {
            var host = await Task.Run(WindowsHost.Scan);
            ShowInventory(host);
            await CheckFolderAsync();
        }
        catch (Exception)
        {
            StatusTitle.Text = "Host check incomplete";
            StatusDetail.Text = "Windows could not finish the check. Try again or review the Windows management services.";
            StatusDot.Fill = (Brush)FindResource("AccentBrush");
        }
        finally
        {
            RefreshButton.Content = "Check again";
            RefreshButton.IsEnabled = ChooseButton.IsEnabled = true;
        }
    }

    internal void ShowInventory(Inventory host)
    {
        ShowHyperV(host.HyperV);
        Installed.Text = Size(host.Memory.Installed);
        Available.Text = Size(host.Memory.Available);
        Usable.Text = Size(host.Memory.Usable);
        Adapters.ItemsSource = host.Adapters?.Select(adapter => new
        {
            adapter.Name,
            Status = adapter.Connected ? "Connected" : "Offline"
        });
        NetworkNote.Text = host.Adapters switch
        {
            null => "Adapter details unavailable",
            [] => "No adapters detected",
            _ when host.Switches is { Length: > 0 } => "Virtual switches · " + string.Join(", ", host.Switches),
            _ when host.Switches is not null => "No virtual switches visible to this account",
            _ => "Virtual switches unavailable"
        };
        Volumes.ItemsSource = host.Volumes.Select(v => new
        {
            v.Root,
            Detail = $"{Size(v.Free)} free of {Size(v.Capacity)}",
            Used = v.Capacity > 0 ? 1 - (double)v.Free / v.Capacity : 0
        });
    }

    private void ShowHyperV(HyperV hyperV)
    {
        LinuxButton.IsEnabled = hyperV.Status == HyperVStatus.Ready;
        StatusTitle.Text = hyperV.Status switch
        {
            HyperVStatus.Ready => "Hyper-V is running",
            HyperVStatus.NotInstalled => "Enable Hyper-V",
            HyperVStatus.FirmwareDisabled => "Enable CPU virtualization",
            HyperVStatus.Unsupported => "Check CPU support",
            HyperVStatus.ToolsMissing => "Install Hyper-V tools",
            HyperVStatus.HypervisorInactive => "Check hypervisor startup",
            HyperVStatus.ManagementStopped => "Start VM management",
            _ => "Check Hyper-V availability"
        };
        StatusDetail.Text = hyperV.Guidance;
        StatusDot.Fill = (Brush)FindResource(hyperV.Status == HyperVStatus.Ready ? "ReadyBrush" : "AccentBrush");
    }

    private void LightingClick(object sender, RoutedEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo(Environment.ProcessPath!, "--lighting")
                { UseShellExecute = true, Verb = "runas" })?.Dispose();
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223) { }
        catch (Win32Exception) { MessageBox.Show(this, "Could not open lighting setup."); }
    }

    private void LinuxClick(object sender, RoutedEventArgs e)
    {
        var script = Path.Join(AppContext.BaseDirectory, "Setup-Linux.ps1");
        var shell = Path.Join(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe");
        var start = new ProcessStartInfo(shell) { UseShellExecute = true, Verb = "runas" };
        foreach (var arg in new[] { "-NoProfile", "-File", script })
            start.ArgumentList.Add(arg);
        if (folder is not null && FolderLabel.Text == folder)
        {
            start.ArgumentList.Add("-Folder");
            start.ArgumentList.Add(folder);
        }
        try { Process.Start(start)?.Dispose(); }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223) { }
        catch (Win32Exception) { MessageBox.Show(this, "Could not start Windows PowerShell."); }
    }

    private async void ChooseClick(object sender, RoutedEventArgs e)
    {
        var picker = new OpenFolderDialog { Title = "Choose an existing VM storage folder" };
        if (picker.ShowDialog(this) != true) return;
        folder = picker.FolderName;
        RefreshButton.IsEnabled = ChooseButton.IsEnabled = false;
        try { await CheckFolderAsync(); }
        finally { RefreshButton.IsEnabled = ChooseButton.IsEnabled = true; }
    }

    private async Task CheckFolderAsync()
    {
        if (folder is null) return;
        var check = await Task.Run(() => StorageFolder.Check(folder));
        FolderLabel.Text = folder;
        FolderLabel.ToolTip = folder;
        FolderDetail.Text = check.Problem ?? $"{Size(check.FreeBytes)} available in this folder";
    }
}

using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media;
using Hwm.Host;

namespace Hwm;

public partial class LightingWindow : Window
{
    private Zone[] zones = [];

    public LightingWindow()
    {
        InitializeComponent();
        Loaded += ScanClick;
    }

    private async void ScanClick(object sender, RoutedEventArgs e)
    {
        Scan.IsEnabled = false;
        Rows.ItemsSource = zones = [];
        Count.Text = "Scanning ASUS Aura…";
        Message.Text = "";
        try
        {
            var connected = await Task.Run(() =>
            {
                using var aura = new AuraController();
                return aura.Scan();
            });
            var saved = LightingFiles.Read<LightingProfile>(LightingFiles.Profile);
            var match = saved?.Matches(connected) == true;
            Rows.ItemsSource = zones = match ? saved!.Zones : connected;
            Hex.Text = match ? saved!.Color : "#FFCCAF";
            Count.Text = $"{zones.Length} lights · ASUS Aura";
            if (saved != null && !match) Message.Text = "Hardware changed. Check every zone before saving a new profile.";
            else if (zones.Length == 0) Message.Text = "No supported zones found. Check the Aura service and scan again.";
            else if (WindowsHost.IsRunning("HwmPortable") != true)
                Message.Text = "Install the HWM Portable service to identify lights and apply settings.";
        }
        catch (Exception)
        {
            Count.Text = "Scan unavailable";
            Message.Text = "Check that ASUS Aura is installed and its lighting service is running. Then scan again.";
        }
        finally { Scan.IsEnabled = true; }
    }

    private int[] Selected()
    {
        var indices = Enumerable.Range(0, zones.Length).Where(i => Rows.SelectedItems.Contains(zones[i])).ToArray();
        if (indices.Length == 0) Message.Text = "Select at least one light first.";
        return indices;
    }

    private void ChangeSelected(Func<Zone, Zone> change)
    {
        var selection = Selected();
        if (selection.Length == 0) return;
        Rows.SelectedItems.Clear();
        foreach (var i in selection) zones[i] = change(zones[i]);
        Rows.Items.Refresh();
        foreach (var i in selection) Rows.SelectedItems.Add(zones[i]);
        Message.Text = "Use Apply & save to keep your changes.";
    }

    private void SelectGroupClick(object sender, RoutedEventArgs e)
    {
        if (Rows.SelectedItem is not Zone selected || selected.Group.Length == 0)
        {
            Message.Text = "Select a light with a group name first.";
            return;
        }
        Rows.SelectedItems.Clear();
        foreach (var zone in zones.Where(z => z.Group == selected.Group)) Rows.SelectedItems.Add(zone);
        GroupName.Text = selected.Group;
    }

    private void SetGroupClick(object sender, RoutedEventArgs e) =>
        ChangeSelected(z => z with { Group = GroupName.Text.Trim() });

    private void OffClick(object sender, RoutedEventArgs e)
    {
        bool turnOff = Rows.SelectedItems.Cast<Zone>().Any(z => !z.AlwaysOff);
        ChangeSelected(z => z with { AlwaysOff = turnOff });
    }

    private void HexChanged(object sender, RoutedEventArgs e) =>
        Sample.Fill = Regex.IsMatch(Hex.Text, "^#[a-fA-F0-9]{6}$")
            ? new SolidColorBrush((Color)ColorConverter.ConvertFromString(Hex.Text)) : null;

    private void Request(Action write, string success)
    {
        if (WindowsHost.IsRunning("HwmPortable") != true)
        {
            Message.Text = "Start the HWM Portable service first.";
            return;
        }
        try
        {
            write();
            Message.Text = success;
        }
        catch (Exception) { Message.Text = "Unable to save lighting settings. Reopen Lighting as administrator."; }
    }

    private void IdentifyClick(object sender, RoutedEventArgs e)
    {
        var selection = Selected();
        if (selection.Length == 0) return;
        Request(() => LightingFiles.Write(LightingFiles.Preview,
            new LightPreview(zones, selection, DateTimeOffset.UtcNow.AddSeconds(4))),
            "Requested four seconds of white light. Saved Always off lights stay dark.");
    }

    private void ApplyClick(object sender, RoutedEventArgs e)
    {
        if (zones.Length == 0 || Sample.Fill == null)
        {
            Message.Text = "Scan for lights and enter a color such as #FFCCAF.";
            return;
        }
        Request(() => LightingFiles.Write(LightingFiles.Profile, new LightingProfile(zones, Hex.Text)),
            "Saved. Check the lights now. Service results appear in the Application log under event 104.");
    }

    private void DisableClick(object sender, RoutedEventArgs e) =>
        Request(LightingFiles.Disable, "Cleared the profile and requested vendor control. Scan again to reset the list.");
}

using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using Hwm.Host;

namespace Hwm;

public partial class LightingWindow : Window
{
    private Zone[] zones = [];

    private LightingFiles files = LightingFiles.Aura;
    private readonly string auraHelp;

    public LightingWindow()
    {
        InitializeComponent();
        auraHelp = Help.Text;
        Loaded += (sender, e) =>
        {
            files = InitialProvider(WindowsHost.IsRunning("LightingService"), OpenRgbController.Installed);
            ScanClick(sender, e);
        };
    }

    internal static LightingFiles InitialProvider(bool? auraRunning, bool peripherals) =>
        peripherals && auraRunning != true ? LightingFiles.Peripherals : LightingFiles.Aura;

    private void ProviderClick(object sender, RoutedEventArgs e)
    {
        files = files.IsPeripheral ? LightingFiles.Aura : LightingFiles.Peripherals;
        GroupName.Clear();
        ScanClick(sender, e);
    }

    private async void ScanClick(object sender, RoutedEventArgs e)
    {
        Scan.IsEnabled = Provider.IsEnabled = false;
        Provider.Visibility = OpenRgbController.Installed || files.IsPeripheral ? Visibility.Visible : Visibility.Collapsed;
        Provider.Content = files.IsPeripheral ? "ASUS Aura" : "Peripherals";
        Disable.Content = files.IsPeripheral ? "Stop managing" : "Use vendor control";
        Help.Text = files.IsPeripheral
            ? "One light per keyboard or mouse. Save a desktop color first so Identify can restore it. Static colors use 50% brightness. Stopping leaves the last color on the devices."
            : auraHelp;
        ShowLights([]);
        Count.Text = $"Scanning {files.Name}…";
        EmptyHint.Text = Count.Text;
        Message.Text = "";
        try
        {
            if (!files.IsPeripheral && Type.GetTypeFromProgID("aura.sdk.1") == null)
            {
                Count.Text = "ASUS Aura SDK unavailable";
                EmptyHint.Text = "Case lighting requires the ASUS Aura SDK. You can use Linux hosting without any lighting software.";
                Help.Text = OpenRgbController.Installed
                    ? "Choose Peripherals above to manage your OpenRGB devices."
                    : "For a supported USB keyboard or mouse, see OpenRGB setup in the lighting guide.";
                return;
            }
            var connected = await Task.Run(() =>
            {
                using var controller = files.Open();
                return controller.Scan();
            });
            var saved = LightingFiles.Read<LightingProfile>(files.Profile);
            var match = saved?.Matches(connected) == true;
            ShowLights(match ? saved!.Zones : connected);
            Hex.Text = match ? saved!.Color : "#FFCCAF";
            if (saved != null && !match) Message.Text = "Hardware changed. Check every zone before saving a new profile.";
            else if (zones.Length > 0 && WindowsHost.IsRunning("HwmPortable") != true)
                Message.Text = "Install the HWM Portable service to identify lights and apply settings.";
        }
        catch (AuraUnavailableException error)
        {
            Count.Text = "Scan unavailable";
            EmptyHint.Text = error.Message;
        }
        catch (Exception)
        {
            Count.Text = "Scan unavailable";
            EmptyHint.Text = files.IsPeripheral
                ? "Check the detector selection. Use distinct keyboards or mice with Static and Off modes."
                : "Check that ASUS Aura is installed and its lighting service is running. Then scan again.";
        }
        finally { Scan.IsEnabled = Provider.IsEnabled = true; }
    }

    internal void ShowLights(Zone[] connected)
    {
        zones = connected;
        bool ready = zones.Length != 0;
        Empty.Visibility = ready ? Visibility.Collapsed : Visibility.Visible;
        EmptyHint.Text = $"No supported lights found. Check {files.Name} and scan again.";
        Instructions.Visibility = SelectionTools.Visibility = ready ? Visibility.Visible : Visibility.Collapsed;
        Apply.IsEnabled = Hex.IsEnabled = ready;
        var rows = zones.Select((zone, index) => new LightRow(index, zone)).ToArray();
        var view = new ListCollectionView(rows);
        view.GroupDescriptions.Add(new PropertyGroupDescription(nameof(LightRow.Controller)));
        Rows.ItemsSource = view;
        var devices = view.Groups!.Count;
        Count.Text = (files.IsPeripheral ? "OpenRGB · " : "") + $"{devices} {(devices == 1 ? "controller" : "controllers")} · {zones.Length} lights";
    }

    private void SelectLights(Func<LightRow, bool> match)
    {
        Rows.SelectedItems.Clear();
        foreach (LightRow row in Rows.Items)
            if (match(row)) Rows.SelectedItems.Add(row);
    }

    private void ControllerClick(object sender, RoutedEventArgs e)
    {
        var group = (CollectionViewGroup)((Button)sender).DataContext;
        SelectLights(row => Equals(row.Controller, group.Name));
        Message.Text = $"Selected all {Rows.SelectedItems.Count} lights on this controller.";
    }

    private void NextClick(object sender, RoutedEventArgs e)
    {
        if (zones.Length == 0) return;
        var current = (Rows.SelectedItem as LightRow)?.Index ?? -1;
        for (int offset = 1; offset <= zones.Length; offset++)
        {
            int index = (current + offset) % zones.Length;
            if (zones[index].AlwaysOff) continue;
            SelectLights(row => row.Index == index);
            Rows.ScrollIntoView(Rows.SelectedItem);
            IdentifyClick(sender, e);
            return;
        }
        Message.Text = "All lights are marked Always off. Clear an exception to identify it.";
    }

    private int[] Selected()
    {
        var indices = Rows.SelectedItems.Cast<LightRow>().Select(row => row.Index).ToArray();
        if (indices.Length == 0) Message.Text = "Select at least one light first.";
        return indices;
    }

    private void ChangeSelected(Func<Zone, Zone> change)
    {
        var selection = Selected();
        if (selection.Length == 0) return;
        foreach (var i in selection) zones[i] = change(zones[i]);
        ShowLights(zones);
        var indices = selection.ToHashSet();
        SelectLights(row => indices.Contains(row.Index));
        Rows.ScrollIntoView(Rows.SelectedItem);
        Message.Text = "Use Apply & save to keep your changes.";
    }

    private void SelectGroupClick(object sender, RoutedEventArgs e)
    {
        if (Rows.SelectedItem is not LightRow { Zone: var selected } || selected.Group.Length == 0)
        {
            Message.Text = "Select a light with a group name first.";
            return;
        }
        SelectLights(row => row.Zone.Group == selected.Group);
        GroupName.Text = selected.Group;
    }

    private void SetGroupClick(object sender, RoutedEventArgs e) =>
        ChangeSelected(z => z with { Group = GroupName.Text.Trim() });

    private void OffClick(object sender, RoutedEventArgs e)
    {
        bool turnOff = Rows.SelectedItems.Cast<LightRow>().Any(row => !row.Zone.AlwaysOff);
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
        if (files.IsPeripheral && !System.IO.File.Exists(files.Profile))
        {
            Message.Text = "Apply and save a desktop color before identifying peripherals.";
            return;
        }
        Request(() => LightingFiles.Write(files.Preview,
            new LightPreview(zones, selection, DateTimeOffset.UtcNow.AddSeconds(files.IsPeripheral ? 7 : 4))),
            "Requested a brief white light. Saved Always off lights stay dark.");
    }

    private void ApplyClick(object sender, RoutedEventArgs e)
    {
        if (zones.Length == 0 || Sample.Fill == null)
        {
            Message.Text = "Scan for lights and enter a color such as #FFCCAF.";
            return;
        }
        Request(() => LightingFiles.Write(files.Profile, new LightingProfile(zones, Hex.Text)),
            "Saved. Check the lights now. Service results appear in the Application log under event 104.");
    }

    private void DisableClick(object sender, RoutedEventArgs e) =>
        Request(files.Disable, files.IsPeripheral ? "Stopped managing peripherals. Your last color stays on the devices." : "Cleared the profile and requested vendor control. Scan again to reset the list.");
}

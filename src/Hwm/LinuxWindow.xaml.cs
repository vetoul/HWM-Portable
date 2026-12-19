using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using Hwm.Host;
using Microsoft.Win32;

namespace Hwm;

public partial class LinuxWindow : Window
{
    private enum Page { Create, Finish, Attach, Copy, Managed }
    private Page Current => (Page)Navigation.SelectedIndex;
    private LinuxInventory? inventory;
    private VmResult? copy;
    private string iso = "", digest = "";
    private ulong? free;
    private bool busy;

    public LinuxWindow(string? folder)
    {
        InitializeComponent();
        Destination.Text = folder ?? "";
        Loaded += RefreshClick;
        foreach (var box in new[] { Target, Maximum, Disk, VmName, Destination, SourceFolder })
            box.TextChanged += (_, _) => ValidateInput();
        Network.SelectionChanged += (_, _) => ValidateInput();
    }

    private static int Number(TextBox box) => int.TryParse(box.Text, out var n) ? n : 0;
    private static Visibility Show(bool visible) => visible ? Visibility.Visible : Visibility.Collapsed;
    private bool Confirm(string prompt) => MessageBox.Show(this, prompt, "Review changes",
        MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes;

    private async Task WorkAsync(string message, Func<Task> work)
    {
        if (busy) return;
        busy = true;
        Body.IsEnabled = Refresh.IsEnabled = false;
        Message.Text = message;
        try { await work(); }
        catch (InvalidDataException ex) { Message.Text = ex.Message; }
        catch (Exception) { Message.Text = "Could not finish setup. Check the extracted package, permissions and Hyper-V Manager."; }
        finally
        {
            busy = false;
            Refresh.IsEnabled = true;
            Body.IsEnabled = inventory != null;
        }
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        if (busy)
        {
            e.Cancel = true;
            Message.Text = "Wait for the current operation to finish before closing.";
        }
    }

    private async void RefreshClick(object sender, RoutedEventArgs e) =>
        await WorkAsync("Checking Hyper-V…", () => RefreshAsync((Page)Math.Max(Navigation.SelectedIndex, 0)));

    private async Task RefreshAsync(Page page, Guid? select = null)
    {
        var data = await LinuxSetup.RunAsync<LinuxInventory>(new { Action = "Inventory" });
        if (ImageChoice.Items.Count == 0)
        {
            var json = File.ReadAllText(Path.Join(AppContext.BaseDirectory, "Installers.json"));
            var images = JsonSerializer.Deserialize<List<InstallImage>>(json)!;
            images.Add(new("custom", "Custom ISO", 0));
            ImageChoice.ItemsSource = images;
            ImageChoice.SelectedIndex = 0;
        }
        await CheckFolderAsync();
        ShowInventory(data, select);
        Navigation.SelectedIndex = (int)page;
        DisplayPage(select);
    }

    internal void ShowInventory(LinuxInventory data, Guid? select = null)
    {
        var network = Network.SelectedItem as string;
        inventory = data;
        Status.Text = $"{data.Guests.Length} registered  ·  {data.Guests.Count(g => g.Managed)} managed";
        ServiceNote.Text = data.Service ? "HWM service running" : "Start the service before attaching a guest.";
        Service.Visibility = Show(!data.Service);
        Network.ItemsSource = data.Switches;
        Network.SelectedItem = network;
        if (Network.SelectedIndex < 0 && data.Switches.Length == 1) Network.SelectedIndex = 0;
        Managed.ItemsSource = data.Guests.Where(g => g.Managed).ToArray();
        if (data.Plan is { } plan)
        {
            if (Target.Text == "") Target.Text = plan.TargetGiB.ToString();
            if (Maximum.Text == "") Maximum.Text = plan.MaximumGiB.ToString();
            MemoryNote.Text = $"Starts with {plan.StartupGiB} GiB. Signed-in services share a soft target. The VM can keep more RAM until Windows reclaims it.";
        }
        DisplayPage(select ?? (Vm.SelectedItem as LinuxVm)?.Id);
    }

    private void Navigate(object sender, SelectionChangedEventArgs e)
    {
        copy = null;
        Scroll.ScrollToTop();
        DisplayPage();
    }

    private void DisplayPage(Guid? selected = null)
    {
        if (inventory == null || Navigation.SelectedIndex < 0) return;
        bool create = Current == Page.Create, attach = Current == Page.Attach;
        bool export = Current == Page.Copy, finish = Current == Page.Finish;
        InstallerCard.Visibility = SizingCard.Visibility = Show(create);
        FolderCard.Visibility = Show(create || (export && copy == null));
        ExportCard.Visibility = Show(export && copy == null);
        SwitchCard.Visibility = Show(create || (export && copy != null));
        VmCard.Visibility = Show(attach || finish);
        PairCard.Visibility = Show(attach);
        Managed.Visibility = Show(Current == Page.Managed);
        Run.Visibility = Show(Current != Page.Managed);
        (TitleText.Text, Intro.Text, Run.Content) = Current switch
        {
            Page.Create => ("Create a Linux VM", "Choose an installer and a local folder. HWM opens the installer on a new virtual disk.", "Create VM"),
            Page.Finish => ("Boot from disk", "Finish installation, enable SSH and shut down Linux. HWM checks the disk and ejects the ISO.", "Boot from disk"),
            Page.Attach => ("Verify Linux", "Start Linux with the ISO detached. HWM checks the host key before sign-in and verifies the guest before adding it.", "Verify & attach"),
            Page.Copy when copy != null => ("Copy ready", "Resolve duplicate addresses and SSH keys before connecting. Use an isolated switch if needed.", "Connect & start"),
            Page.Copy => ("Copy a full export", "Choose a trusted, powered-off export. The copy gets a new ID and starts with its network disconnected.", "Copy export"),
            _ => ("Managed guests", "Assigned RAM can change. The signed-in target applies to standard Linux services.", "")
        };
        var choices = inventory.Guests.Where(g => !g.Managed && (!finish || g.Target.HasValue)).ToArray();
        Vm.ItemsSource = choices;
        Vm.SelectedItem = choices.SingleOrDefault(g => g.Id == selected);
        if (Vm.SelectedIndex < 0 && choices.Length == 1) Vm.SelectedIndex = 0;
        ValidateInput();
    }

    private void VmChanged(object sender, SelectionChangedEventArgs e)
    {
        var vm = Vm.SelectedItem as LinuxVm;
        VmNote.Text = vm == null ? "Choose a guest by its Hyper-V ID." : vm.Budget;
        Address.Clear();
        Fingerprint.Clear();
        Identity.Clear();
        User.Clear();
        Port.Text = "22";
        Auto.IsChecked = false;
        PairTarget.IsReadOnly = vm?.Target != null;
        PairTarget.Text = (vm?.Target ?? Math.Min(2, (vm?.Maximum ?? 0) / 1024)).ToString();
        ValidateInput();
    }

    private VmCreation Creation() => new(VmName.Text.Trim(), Destination.Text, Network.SelectedItem as string ?? "",
        (ImageChoice.SelectedItem as InstallImage)?.Id ?? "", iso, digest, Number(Maximum), Number(Target), Number(Disk));

    private void ValidateInput()
    {
        if (inventory == null || Navigation.SelectedIndex < 0) return;
        var vm = Vm.SelectedItem as LinuxVm;
        var problem = Current switch
        {
            Page.Create => Creation().Problem(inventory.Plan, ImageChoice.SelectedItem as InstallImage, free),
            Page.Copy when copy != null => Network.SelectedItem == null ? "Select an isolated switch." : null,
            Page.Copy => free == null || SourceFolder.Text == "" ? "Choose both folders." : null,
            Page.Finish => vm?.State == "Off" ? null : "Select a powered-off VM created by HWM.",
            Page.Attach when !inventory.Service => "Install or start the HWM service first.",
            Page.Attach => vm?.State == "Running" ? null : "Select a running VM. Refresh after starting it.",
            _ => Managed.Items.Count == 0 ? "No verified guests yet. Choose Attach a VM to get started." : null
        };
        Run.IsEnabled = problem == null;
        Message.Text = problem ?? (Current == Page.Copy && copy != null ? $"{copy.Name} · {copy.Id}" : "");
    }

    private void ImageChanged(object sender, SelectionChangedEventArgs e) => ClearClick(sender, e);

    private void ClearClick(object sender, RoutedEventArgs e)
    {
        iso = digest = Digest.Text = "";
        Digest.Visibility = ClearIso.Visibility = Visibility.Collapsed;
        IsoNote.ToolTip = null;
        IsoNote.Text = ImageChoice.SelectedItem is InstallImage { Id: "custom" }
            ? "Select an x64 UEFI installer" : "Download and verify automatically";
        ValidateInput();
    }

    private async void IsoClick(object sender, RoutedEventArgs e)
    {
        var picker = new OpenFileDialog { Filter = "Installer images (*.iso)|*.iso" };
        if (picker.ShowDialog(this) != true) return;
        ClearClick(sender, e);
        await WorkAsync("Reading installer…", async () =>
        {
            if (ImageChoice.SelectedItem is InstallImage { Id: "custom" })
            {
                await using var file = File.OpenRead(picker.FileName);
                digest = Convert.ToHexString(await SHA256.HashDataAsync(file));
                Digest.Visibility = Visibility.Visible;
                Digest.Text = $"Verify SHA-256 with the publisher before continuing.\n{digest}";
            }
            iso = picker.FileName;
            IsoNote.Text = Path.GetFileName(iso);
            IsoNote.ToolTip = iso;
            ClearIso.Visibility = Visibility.Visible;
            ValidateInput();
        });
    }

    private async Task CheckFolderAsync()
    {
        var folderPath = Destination.Text;
        var folder = await Task.Run(() => StorageFolder.Check(folderPath));
        free = folder.FreeBytes;
        Space.Text = free.HasValue ? $"{free / (double)(1L << 30):N1} GiB available · Fixed NTFS or ReFS drives only" : folder.Problem;
        ValidateInput();
    }

    private async void FolderClick(object sender, RoutedEventArgs e)
    {
        var picker = new OpenFolderDialog { Title = "VM storage" };
        if (picker.ShowDialog(this) != true) return;
        Destination.Text = picker.FolderName;
        await WorkAsync("Checking storage…", CheckFolderAsync);
    }

    private void SourceClick(object sender, RoutedEventArgs e)
    {
        var picker = new OpenFolderDialog { Title = "Full Hyper-V export" };
        if (picker.ShowDialog(this) == true) SourceFolder.Text = picker.FolderName;
    }

    private void IdentityClick(object sender, RoutedEventArgs e)
    {
        var picker = new OpenFileDialog { Title = "SSH identity file" };
        if (picker.ShowDialog(this) == true) Identity.Text = picker.FileName;
    }

    private async void ServiceClick(object sender, RoutedEventArgs e)
    {
        if (!Confirm("Install or start the automatic HWM Portable service as LocalService?")) return;
        await WorkAsync("Starting the service…", async () =>
        {
            await LinuxSetup.RunAsync<object>(new { Action = "InstallService" });
            await RefreshAsync(Current);
        });
    }

    private async void RunClick(object sender, RoutedEventArgs e)
    {
        ValidateInput();
        if (!Run.IsEnabled) return;
        var selected = Vm.SelectedItem as LinuxVm;
        switch (Current)
        {
            case Page.Create:
                var plan = Creation();
                if (!Confirm($"Create {plan.Name} in {plan.Folder} on {plan.Switch} with a {plan.Disk} GiB disk and up to {plan.Maximum} GiB RAM?" +
                    (plan.Image == "custom" ? "\n\nProceed only if you trust the image and verified its digest." : ""))) return;
                await WorkAsync("Preparing the installer and creating your VM. Large images can take several minutes…", async () =>
                {
                    var created = await LinuxSetup.RunAsync<VmResult>(plan);
                    await RefreshAsync(Page.Finish, created.Id);
                    var console = new ProcessStartInfo(Path.Join(Environment.SystemDirectory, "vmconnect.exe"))
                    {
                        UseShellExecute = true, ArgumentList = { ".", created.Name }
                    };
                    Process.Start(console)?.Dispose();
                });
                break;
            case Page.Finish:
                if (!Confirm($"Detach the installer and boot {selected!.Name} from its system disk?")) return;
                await WorkAsync("Booting Linux…", async () =>
                {
                    await LinuxSetup.RunAsync<VmResult>(new { Action = "Boot", selected.Id });
                    await RefreshAsync(Page.Attach, selected.Id);
                });
                break;
            case Page.Copy:
                var connecting = copy != null;
                if (!Confirm(connecting ? $"Connect {copy!.Name} to {Network.SelectedItem} and start the copy?" :
                    $"Copy the export to a new folder in {Destination.Text}? Only import a trusted export.")) return;
                await WorkAsync(connecting ? "Starting the copy…" : "Checking the export and copying disks…", async () =>
                {
                    var result = await LinuxSetup.RunAsync<VmResult>(new
                    {
                        Action = connecting ? "ConnectCopy" : "Copy", Id = copy?.Id,
                        Source = SourceFolder.Text, Folder = Destination.Text, Switch = Network.SelectedItem
                    });
                    if (connecting) await RefreshAsync(Page.Attach, result.Id);
                    else { copy = result; DisplayPage(); }
                });
                break;
            case Page.Attach:
                await AttachAsync(selected!);
                break;
        }
    }

    private async Task AttachAsync(LinuxVm vm)
    {
        var request = new
        {
            vm.Id, Address = Address.Text.Trim(), Port = Number(Port), Fingerprint = Fingerprint.Text.Trim(),
            User = User.Text.Trim(), Identity = Identity.Text.Trim(), Target = Number(PairTarget), Auto = Auto.IsChecked == true
        };
        if (!IPAddress.TryParse(request.Address, out var ip) || ip.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork ||
            IPAddress.IsLoopback(ip) || request.Port is < 1 or > 65535 ||
            !Regex.IsMatch(request.Fingerprint, @"\ASHA256:[A-Za-z0-9+/]{43}\z") ||
            !Regex.IsMatch(request.User, @"\A[a-z_][a-z0-9_-]{0,31}\z") ||
            request.Target < 1 || request.Target > vm.Maximum / 1024)
        {
            Message.Text = "Check the address, port, Ed25519 fingerprint, account and service target.";
            return;
        }
        if (!Confirm($"Verify {vm.Name} and install a restricted account, sudo rule, helper and timer?\n\n" +
            $"Standard services will share a {request.Target} GiB target and {vm.Cpu}% CPU while signed in.")) return;
        await WorkAsync("Complete SSH sign-in in the terminal. Waiting for policy verification…", async () =>
        {
            await LinuxSetup.PairAsync(request);
            await RefreshAsync(Page.Managed);
            Message.Text = $"{vm.Name} verified and attached.";
        });
    }
}

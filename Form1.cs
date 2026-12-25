using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace VMwareTimeSyncDisabler
{
    public partial class Form1 : Form
    {
        private readonly string inventoryPath;

        public Form1() : this(VmwareLibrary.DefaultInventoryPath)
        {
        }

        internal Form1(string inventoryPath)
        {
            this.inventoryPath = inventoryPath;
            InitializeComponent();
        }

        private void Form1_Load(object sender, EventArgs e)
        {
            LoadLibrary();
        }

        private void refreshButton_Click(object sender, EventArgs e)
        {
            LoadLibrary();
        }

        private void vmListView_SelectedIndexChanged(object sender, EventArgs e)
        {
            UpdateDisableButton();
        }

        private void disableButton_Click(object sender, EventArgs e)
        {
            DisableTimeSync(SelectedMachines().ToList());
        }

        private void openFileButton_Click(object sender, EventArgs e)
        {
            if (openFileDialog1.ShowDialog() == DialogResult.OK)
            {
                DisableTimeSync(new List<VirtualMachine> { new VirtualMachine(openFileDialog1.FileName) });
            }
        }

        private IEnumerable<VirtualMachine> SelectedMachines()
        {
            return vmListView.SelectedItems.Cast<ListViewItem>().Select(item => (VirtualMachine)item.Tag);
        }

        private void UpdateDisableButton()
        {
            disableButton.Enabled = SelectedMachines()
                .Any(vm => vm.State == TimeSyncState.Enabled || vm.State == TimeSyncState.EventsOnly);
        }

        private void LoadLibrary()
        {
            List<VirtualMachine> machines = new List<VirtualMachine>();
            string status = null;
            try
            {
                machines = VmwareLibrary.Load(inventoryPath);
                if (machines.Count == 0)
                {
                    status = "There are no VMs in VMware's library. You can still open a .vmx file.";
                }
            }
            catch (Exception ex) when (ex is FileNotFoundException || ex is DirectoryNotFoundException)
            {
                status = "VMware's library wasn't found. You can still open a .vmx file.";
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                status = "Couldn't read VMware's library: " + ex.Message;
            }

            HashSet<string> selectedPaths = new HashSet<string>(
                SelectedMachines().Select(vm => vm.VmxPath), StringComparer.OrdinalIgnoreCase);

            vmListView.BeginUpdate();
            vmListView.Items.Clear();
            foreach (VirtualMachine vm in machines)
            {
                ListViewItem item = CreateItem(vm);
                item.Selected = selectedPaths.Contains(vm.VmxPath);
                vmListView.Items.Add(item);
            }
            vmListView.EndUpdate();

            statusLabel.Text = status ?? string.Format("Time sync is fully disabled in {0} of {1} VMs",
                machines.Count(vm => vm.State == TimeSyncState.Disabled), machines.Count);
            UpdateDisableButton();
        }

        private static ListViewItem CreateItem(VirtualMachine vm)
        {
            string state;
            string toolTip;
            Color color;
            switch (vm.State)
            {
                case TimeSyncState.Disabled:
                    state = "Disabled";
                    toolTip = "VMware never syncs this VM's clock";
                    color = Color.Green;
                    break;
                case TimeSyncState.EventsOnly:
                    state = "On some events";
                    toolTip = "No periodic sync, but the clock is still synced on:";
                    color = Color.DarkOrange;
                    break;
                case TimeSyncState.Enabled:
                    state = "Enabled";
                    toolTip = "The clock is synced periodically";
                    if (vm.ActiveSyncEvents.Count > 0)
                    {
                        toolTip += ", and on:";
                    }
                    color = Color.Firebrick;
                    break;
                default:
                    state = "Unknown";
                    toolTip = vm.Problem;
                    color = SystemColors.GrayText;
                    break;
            }

            if (vm.State != TimeSyncState.Unknown)
            {
                toolTip += string.Concat(vm.ActiveSyncEvents.Select(syncEvent => "\n  - " + syncEvent));
            }

            ListViewItem item = new ListViewItem(vm.Name)
            {
                Tag = vm,
                ToolTipText = toolTip,
                UseItemStyleForSubItems = false,
            };
            item.SubItems.Add(state).ForeColor = color;
            item.SubItems.Add(vm.Problem ?? (vm.IsInUse ? "Open in VMware" : ""));
            item.SubItems.Add(vm.VmxPath);
            return item;
        }

        private void DisableTimeSync(List<VirtualMachine> machines)
        {
            List<string> disabled = new List<string>();
            List<string> alreadyDisabled = new List<string>();
            List<string> failed = new List<string>();
            foreach (VirtualMachine vm in machines)
            {
                try
                {
                    (vm.DisableTimeSync() ? disabled : alreadyDisabled).Add(vm.Name);
                }
                catch (Exception ex) when (ex is InvalidOperationException || ex is IOException || ex is UnauthorizedAccessException)
                {
                    failed.Add(vm.Name + " (" + ex.Message + ")");
                }
            }

            LoadLibrary();

            List<string> message = new List<string>();
            AddSection(message, "Time sync disabled successfully:", disabled);
            AddSection(message, "Time sync was already disabled:", alreadyDisabled);
            AddSection(message, "Couldn't disable time sync:", failed);
            MessageBox.Show(this, string.Join("\n\n", message), Text, MessageBoxButtons.OK,
                failed.Count > 0 ? MessageBoxIcon.Warning : MessageBoxIcon.Information);
        }

        private static void AddSection(List<string> message, string title, List<string> names)
        {
            if (names.Count > 0)
            {
                message.Add(title + string.Concat(names.Select(name => "\n  - " + name)));
            }
        }
    }
}

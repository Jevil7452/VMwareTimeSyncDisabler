using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace VMwareTimeSyncDisabler
{
    /// <summary>
    /// Reads the list of VMs shown in VMware Workstation's library.
    /// </summary>
    internal static class VmwareLibrary
    {
        public static readonly string DefaultInventoryPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "VMware", "inventory.vmls");

        public static List<VirtualMachine> Load(string inventoryPath)
        {
            Dictionary<string, string> entries = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (KeyValuePair<string, string> entry in new VmwareConfigFile(inventoryPath).Entries)
            {
                entries[entry.Key] = entry.Value;
            }

            // Removed VMs stay in the file with an empty path, and folders have a path that isn't a .vmx
            return entries.Keys
                .Select(key => Regex.Match(key, @"^vmlist(\d+)\.config$", RegexOptions.IgnoreCase))
                .Where(match => match.Success && entries[match.Value].EndsWith(".vmx", StringComparison.OrdinalIgnoreCase))
                .OrderBy(match => long.Parse(match.Groups[1].Value))
                .Select(match =>
                {
                    string name;
                    entries.TryGetValue("vmlist" + match.Groups[1].Value + ".DisplayName", out name);
                    return new VirtualMachine(entries[match.Value], name);
                })
                .ToList();
        }
    }
}

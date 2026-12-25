using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace VMwareTimeSyncDisabler
{
    internal enum TimeSyncState
    {
        /// <summary>The .vmx file is missing, encrypted or unreadable.</summary>
        Unknown,

        /// <summary>The guest's clock is synced periodically.</summary>
        Enabled,

        /// <summary>No periodic sync, but some events (resume, snapshots...) still sync the clock.</summary>
        EventsOnly,

        /// <summary>All of VMware's time sync is off.</summary>
        Disabled,
    }

    internal class VirtualMachine
    {
        private const string PeriodicSyncKey = "tools.syncTime";

        // One-off syncs. VMware does these unless they're explicitly turned off.
        private static readonly Dictionary<string, string> EventSyncKeys = new Dictionary<string, string>
        {
            { "time.synchronize.continue", "taking a snapshot" },
            { "time.synchronize.restore", "restoring a snapshot" },
            { "time.synchronize.resume.disk", "resuming from suspend" },
            { "time.synchronize.shrink", "shrinking a disk" },
            { "time.synchronize.tools.startup", "VMware Tools startup" },
            { "time.synchronize.tools.enable", "enabling periodic sync" },
            { "time.synchronize.resume.host", "the host waking up" },
        };

        public VirtualMachine(string vmxPath, string libraryName = null)
        {
            VmxPath = vmxPath;
            Name = string.IsNullOrEmpty(libraryName) ? Path.GetFileNameWithoutExtension(vmxPath) : libraryName;
            ActiveSyncEvents = new List<string>();
            Refresh();
        }

        public string VmxPath { get; private set; }

        public string Name { get; private set; }

        public TimeSyncState State { get; private set; }

        /// <summary>Descriptions of the events that still sync the clock.</summary>
        public List<string> ActiveSyncEvents { get; private set; }

        /// <summary>Why the state is unknown, or null.</summary>
        public string Problem { get; private set; }

        public bool IsInUse { get; private set; }

        /// <summary>Reads the current state from the .vmx file.</summary>
        public void Refresh()
        {
            State = TimeSyncState.Unknown;
            ActiveSyncEvents.Clear();
            Problem = null;
            IsInUse = false;

            if (!File.Exists(VmxPath))
            {
                Problem = "File not found";
                return;
            }

            try
            {
                IsInUse = IsLocked(VmxPath);

                VmwareConfigFile vmx = new VmwareConfigFile(VmxPath);
                string displayName = vmx.GetValue("displayName");
                if (!string.IsNullOrEmpty(displayName))
                {
                    Name = displayName;
                }

                // In a fully encrypted VM the settings are inside encryption.data. Partial encryption
                // (used for a virtual TPM) leaves them readable.
                if (vmx.GetValue("encryption.data") != null &&
                    !string.Equals(vmx.GetValue("vmx.encryptionType"), "partial", StringComparison.OrdinalIgnoreCase))
                {
                    Problem = "Encrypted";
                    return;
                }

                ActiveSyncEvents.AddRange(EventSyncKeys.Where(key => !IsFalse(vmx.GetValue(key.Key))).Select(key => key.Value));

                string periodic = vmx.GetValue(PeriodicSyncKey);
                if (periodic != null && !IsFalse(periodic))
                {
                    State = TimeSyncState.Enabled;
                }
                else
                {
                    State = ActiveSyncEvents.Count > 0 ? TimeSyncState.EventsOnly : TimeSyncState.Disabled;
                }
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                Problem = ex.Message;
            }
        }

        /// <summary>
        /// Turns off all time sync in the .vmx file.
        /// </summary>
        /// <returns>False if it was already off.</returns>
        /// <exception cref="InvalidOperationException">The file can't be changed right now.</exception>
        public bool DisableTimeSync()
        {
            // The VM could have been opened or changed since the list was loaded
            Refresh();

            if (Problem != null)
            {
                throw new InvalidOperationException(Problem);
            }

            if (State == TimeSyncState.Disabled)
            {
                return false;
            }

            if (IsInUse)
            {
                throw new InvalidOperationException("Open in VMware, close it there first");
            }

            VmwareConfigFile vmx = new VmwareConfigFile(VmxPath);
            vmx.SetValue(PeriodicSyncKey, "FALSE");
            foreach (string key in EventSyncKeys.Keys)
            {
                vmx.SetValue(key, "FALSE");
            }
            vmx.Save();

            Refresh();
            return true;
        }

        private static bool IsFalse(string value)
        {
            return value != null && (value.Equals("FALSE", StringComparison.OrdinalIgnoreCase) || value == "0");
        }

        /// <summary>
        /// Checks the lock VMware keeps next to the .vmx file while the VM is open.
        /// </summary>
        private static bool IsLocked(string vmxPath)
        {
            string lockDirectory = vmxPath + ".lck";
            return Directory.Exists(lockDirectory) &&
                Directory.GetFiles(lockDirectory, "*.lck").Any(file => !IsStaleLock(file));
        }

        /// <summary>
        /// Locks are left behind if VMware crashes. A lock names its owner as "pid-startTime(process)",
        /// so it's stale if that process is gone. When in doubt, the lock counts as valid.
        /// </summary>
        private static bool IsStaleLock(string lockFile)
        {
            // On a network share, the owner could be running on another computer
            string root = Path.GetPathRoot(Path.GetFullPath(lockFile));
            if (root.StartsWith(@"\\") || new DriveInfo(root).DriveType == DriveType.Network)
            {
                return false;
            }

            string content;
            try
            {
                content = File.ReadAllText(lockFile);
            }
            catch (FileNotFoundException)
            {
                return true;
            }
            catch (IOException)
            {
                return false;
            }

            Match owner = Regex.Match(content, @"\b(\d+)-(\d+)\([^)]*\)");
            int processId;
            long startTime;
            if (!owner.Success || !int.TryParse(owner.Groups[1].Value, out processId) ||
                !long.TryParse(owner.Groups[2].Value, out startTime))
            {
                return false;
            }

            try
            {
                using (Process process = Process.GetProcessById(processId))
                {
                    // Process IDs get reused, so the start time has to match too
                    long difference = process.StartTime.ToFileTimeUtc() - startTime;
                    return Math.Abs(difference) > TimeSpan.TicksPerSecond;
                }
            }
            catch (ArgumentException)
            {
                // Not running
                return true;
            }
            catch (InvalidOperationException)
            {
                // Exited just now
                return true;
            }
            catch (Win32Exception)
            {
                // Running, but we're not allowed to look at it
                return false;
            }
        }
    }
}

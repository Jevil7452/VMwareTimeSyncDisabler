# VMwareTimeSyncDisabler
A tool to disable VMware's automatic time sync in a VM.

It lists the VMs in VMware Workstation's library (`%APPDATA%\VMware\inventory.vmls`) and shows the state of the time sync in each one:

- **Enabled** - the clock is synced periodically
- **On some events** - no periodic sync, but the clock is still synced on things like resuming the VM or restoring a snapshot (hover over the VM to see which)
- **Disabled** - all of VMware's time sync is off
- **Unknown** - the .VMX file is missing, encrypted or can't be read

Select one or more VMs and click "Disable time sync". For a VM that isn't in the library, use "Disable in file..." to pick its .VMX file. VMs that are open in VMware have to be closed there first.

Note: The tool only sets the following lines in a .VMX file:
```
tools.syncTime = "FALSE"
time.synchronize.continue = "FALSE"
time.synchronize.restore = "FALSE"
time.synchronize.resume.disk = "FALSE"
time.synchronize.shrink = "FALSE"
time.synchronize.tools.startup = "FALSE"
time.synchronize.tools.enable = "FALSE"
time.synchronize.resume.host = "FALSE"
```
The state shown is the one in the .VMX file. The guest OS can still sync the time in other ways.

## License
[0BSD](LICENSE)

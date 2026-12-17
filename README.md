# Find Support for Tekla Structures 2024

Open **Supplemental Steel > Find Support** to keep the search box and support list beside the model. You can also open Find Support from the side-pane icons. Hold Ctrl when opening another pane to keep both visible.

## Install

Close Tekla, run the Windows EXE from [GitHub Releases](https://github.com/JGtz-BMcD/Tekla-Find-Support/releases), and reopen your model. Setup installs into the standard 2024 common environment and requires administrator access. The same installer upgrades an earlier version. Windows Installed Apps lists the uninstaller.

## Find a support

Type a tag or number in **Support number or tag**. The default **All supports** list merges tags across all three sources. Press Enter on a unique match, or select a result and choose **Go to support**. All supports opens tagged Tekla steel first and falls back to the mechanical reference location.

| Filter | Use it for |
| --- | --- |
| Steel in Tekla | Backcheck modeled supplemental steel and optionally select its welds. Refresh after modeling or retagging parts. |
| Mechanical locations | Jump to the pipe support in the reference model, including before supplemental steel exists. |
| Workbook tags | Review engineering scope and status. Open the mechanical location when available, or fall back to tagged Tekla steel. A workbook-only tag stays searchable until it has a model location. |
Choose **Data sources** to connect your engineering workbook and aligned mechanical support index. Use a local path or SharePoint link. The workbook supplies tag and status information. The schema 3 location index supplies mechanical positions and needs matching, distributed Tekla steel anchors to verify alignment. A matching mechanical support can be framed before that support's supplemental steel is modeled. **Go from Excel cell** reads the selected tag in desktop Excel and looks for its mechanical location first.

Select a result and click **Section here** in the pane or ribbon to frame and section it immediately. With no result selected, the command prompts for a point on the reference geometry. **Pick in model** starts a fresh point pick at any time. The result list also has a **Section this support** context action. Use **Larger box**, **Smaller box** and **Clear box** from the ribbon or pane. **View settings** controls section clearance and nearby labels. The initial nearby-label limit is 50.

**About** shows the installed version and latest check. While the finder is in use, it queries the repository's latest stable release on first use and every seven days after a successful check. An available update appears on the About button. Choose **Check now** to retry manually. An update requires running the new installer. Checking sends the application version to GitHub and does not send model identifiers, workbook links or support tags.

## Build

On Windows with Tekla Structures 2024 and .NET Framework 4.8 installed, run:

```powershell
.\Build.ps1
.\Build-Installer.ps1 -MakeNsis 'C:\Program Files (x86)\NSIS\makensis.exe'
```

Build.ps1 accepts an alternate Tekla bin path. It uses local Tekla assemblies as compile-time references and retrieves a checksum-pinned Microsoft WebView2 SDK for the SharePoint reader. The installer includes the WebView2 redistributables and their license. SharePoint sign-in uses the workstation's WebView2 runtime and the user's own account.

For a team-specific installer, pass `-LocationIndex`, `-TeamSettings` and `-InternalName` to Build-Installer.ps1. The index's DefaultTeklaModel scopes the profile to its model. Distribute that installer internally. Publish only the plain versioned EXE. The public installer preserves an existing team profile during upgrades.

## Release history

### 1.1.0

Adds a native WPF search field, a combined support list with source filters, one-click sectioning and larger dialogs with visible action buttons.

### 1.0.1

Uses TLS 1.2 for the GitHub release check on .NET Framework hosts.

### 1.0.0

First docked release for Tekla 2024, with native ribbon commands, version information, weekly release checks and a Windows installer.

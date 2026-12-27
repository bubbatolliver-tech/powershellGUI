# powershellGUI 3.1

A portable, offline Windows console for 53 built-in administrative tasks and your own trusted PowerShell buttons.

Version 3.1 adds optional GitHub update checks. PowerShell 7 support and consent-based RDP session shadowing remain available.

## Check for updates

Select **Check for updates** below the PowerShell selector. The app compares its installed version with the latest stable release on GitHub. If a newer version is available, select **View release on GitHub** to read the notes and choose whether to download it. The app never downloads or runs a replacement automatically.

Select **Check GitHub on startup** for one background check each time you open the dashboard. This option starts off. Clear it to return to manual checks. The choice is stored per Windows profile in `%LOCALAPPDATA%\powershellGUI\updates.txt`. An offline PC can keep using the app. Retry the check when connected.

Checks use HTTPS to request public release metadata from `api.github.com`. GitHub sees the connection's public IP and a generic app identifier. The checker sends no credentials, installed version, domain settings, computer list, usernames or commands. **Ask offline** continues to work locally.

If you use 3.0 or earlier, download 3.1 manually once. Verify the file below, close the old app and open the new executable. Keep your existing Windows profile to reuse its settings and custom buttons.

## Download and verify

Get **powershellGUI.exe** and **SHA256SUMS.txt** from the [latest release](https://github.com/bubbatolliver-tech/powershellGUI/releases/latest). In the download folder, run this PowerShell check before opening the app.

```powershell
$expected = ((Get-Content .\SHA256SUMS.txt -Raw) -split '\s+')[0]
if ((Get-FileHash .\powershellGUI.exe -Algorithm SHA256).Hash -ne $expected) {
    throw 'Checksum mismatch. Do not run this file.'
}
'Checksum matches.'
```

The checksum checks file integrity. The executable is unsigned and requests administrator privileges. Follow your organization's application approval process. See **First run** below for setup.

## Automated builds and releases

[Build powershellGUI](https://github.com/bubbatolliver-tech/powershellGUI/actions/workflows/build.yml) compiles every push to `main` and every pushed tag starting with `v`. A successful build provides a **powershellGUI-win-x64** artifact with the executable and checksum for 30 days. It checks the architecture, version and administrator manifest. Run `test.cmd` locally for the full Windows and RSAT tests.

To publish a new version, update the assembly and file versions in `powershellGUI.cs`, the version in `app.manifest`, the labels in `Main.xaml` and the README. Test and push the changes to `main`. In **Actions**, choose **Build powershellGUI** and **Run workflow** on `main`. Enter a new matching tag such as `v3.2` for version `3.2.0.0` and a release summary. The workflow creates the tag and publishes the verified files. Leave the tag field empty for a build without publication.

Every build runs `test.cmd --updates` against simulated release data. Release builds also use `Tests.exe --live-updates` to confirm that the compiled checker can read the public GitHub release endpoint before publishing.

## Build and start

From a Windows x64 checkout, run **build.cmd** in the project root. Open **powershellGUI.exe**, review the administrator prompt and choose **Edit target**. The placeholder domain is intentionally unreachable. Set your own DNS domain and controller locally. Run **This PC → Check setup** to check the installed modules and controller name. See **Source and verification** for the test suite.

## Choose a PowerShell version

The selector below your account in the lower-left corner shows the installed engine. The app uses the standard 64-bit installation at `C:\Program Files\PowerShell\7\pwsh.exe` by default. If that installation is unavailable, it uses Windows PowerShell 5.1. Elevated commands use fixed installation paths. User aliases, Store shims, portable copies and preview builds in other directories are not selected.

- **PowerShell 7** runs the built-in Active Directory commands, local and server checks, and your own scripts. The selected engine handles 41 of the 53 built-in commands.
- **Windows PowerShell 5.1** runs the 12 built-in commands that use the GroupPolicy module. These tiles show **PS 5.1** when PowerShell 7 is selected. Select 5.1 manually for custom scripts that depend on older modules. A failed command is never automatically retried under a different engine.
- **Check setup** shows the actual engine version, Active Directory availability, the Group Policy module in 5.1, and domain controller DNS resolution. Run previews, confirmation screens and history identify the engine.
- **AD computers** and **Find by username** use Windows directory and session APIs. **Assist**, **View Only** and **Connect** use the Windows Remote Desktop client directly.

To verify a PowerShell 7 custom button, save `$PSVersionTable.PSVersion.ToString()` under **+ Button**, review the command and run it. It should report a version beginning with 7 when the selector shows PowerShell 7.

## Upgrading from version 2.8

Close the older app and open **powershellGUI.exe**. For each settings file, powershellGUI first checks `%LOCALAPPDATA%\powershellGUI` and then reads the previous `FalconPowerShell` folder if the new file is absent. Saving a change writes to the new folder. Previous preferences, buttons and GPO backups stay in place. Review custom scripts for compatibility before running them. The engine preference is stored separately in `engine.txt`.

## Administrator startup

Double-click the executable. Windows may ask for approval or credentials for an authorized administrator. If you cancel, powershellGUI stays closed. When the app opens, look for **Administrator** under the Windows account at the lower left. If you use a shortcut, update it to point to version 3.1.

All PowerShell tasks and custom scripts run with powershellGUI's elevated privileges. Only run scripts you trust. If you provide credentials for a different account, verify the name at the lower left, the saved target and the account's domain permissions before running commands. powershellGUI uses that account's profile and settings. Local administrator rights alone do not grant domain access or authorize remote support.

## First run

1. Open powershellGUI.exe on a 64-bit Windows desktop with .NET Framework 4.8 and Windows PowerShell 5.1. Install the standard x64 edition of PowerShell 7 for the new engine. The executable is unsigned. Follow your organization's application approval process. You can keep earlier versions alongside it.
2. Check the target at the top. The first-run placeholders are `example.invalid` and `dc01.example.invalid`. Choose **Edit target** and enter your DNS domain and domain controller before using directory commands. Specify its full DNS name. powershellGUI reuses your saved target, favorites and personal buttons.
3. **AD computers** opens at startup and reads computer accounts from the configured domain controller using your signed-in Windows account. It searches the full domain subtree in pages of 500, including the default Computers container and nested OUs. Results reflect what you have permission to read. This list uses Windows LDAP directly and does not require the ActiveDirectory PowerShell module.
4. Click **Connect** beside a computer to open Windows Remote Desktop for that target. Alternatively, select a row to inspect the DNS name and directory path, then click **Connect selected** or press Enter. Sign in through Windows. The network indicator reports ping reachability from this PC.
5. For the separate PowerShell commands, open **This PC → Check setup** to check the ActiveDirectory and GroupPolicy RSAT modules and the controller's DNS record.

## Find a computer by username

1. Let **AD computers** load, then choose **Find by username**. If you need to change the domain or refresh the computer list, do that on **AD computers** first.
2. Enter an exact Windows logon name such as `jsmith` or `EXAMPLE\jsmith`. Capitalization is ignored. A bare name can match local accounts or another domain with the same username. Check the **Account** column. Use the short domain name to narrow the search. Email addresses, display names and wildcards are unsupported.
3. Leave **All computers** selected to include every loaded row, even those off screen. **Filtered** uses the current filters from **AD computers**. Click **Search** or press Enter. powershellGUI checks Windows sessions with your existing permissions and shows matches as they arrive. Large lists can take time.
4. Only sessions Windows reports as **Active** appear in these results and counts. A computer's ping status does not determine the user's session state. Disconnected and other inactive sessions remain visible under **AD computers**. Each result is a snapshot. Check the computer, account and check time and repeat the search if necessary. **Assist** requests control. **View Only** requests viewing. **Connect** opens a separate Windows sign-in and can interrupt the user.
5. Use **Stop** to keep the matches so far and stop scheduling checks. Leaving the page clears the search. Repeat the search for a fresh snapshot.

**Partial results** means some computers could not be checked. Review the counts for denied access, unavailable computers and skipped names. Only computer names within the configured DNS domain are eligible for session queries. An empty result only applies to the sessions Windows made visible to your account on the computers checked. powershellGUI does not save a search history.

## Help someone on their current desktop

1. Open **Find by username** or click the signed-in user in **AD computers**. Confirm the computer, account and active session ID. Each active session has its own controls.
2. Choose **View Only** to watch without keyboard or mouse control. Choose **Assist** to request control of the existing desktop. The separate **Connect** button opens a conventional Remote Desktop sign-in and may interrupt the user.
3. Windows asks the remote user for permission. Ask them to verify the helper’s identity and request type before accepting. If they decline, stop. The powershellGUI status reports that the client opened. It cannot confirm approval or a connection.
4. Close the shadow window to end the help session. Leave the other user signed in.

powershellGUI rechecks the session immediately before launching. The account, domain, session ID, station and active state must still match. A stale result, ambiguous ID or unavailable session query stops the request. If a computer lacks a verified AD DNS name within the selected domain, both actions are unavailable.

powershellGUI uses the Windows system copy of mstsc.exe with /v and /shadow. Only Assist adds /control. Both keep the default permission request. Neither retries without consent or falls back to a separate sign-in. Windows enforces permissions and presents the prompt.

### Check Assist

Select a result and click **Check Assist** to verify the local client and refresh the selected session. If permitted, powershellGUI also reads the target computer’s Shadow policy using Remote Registry. The result is advisory. An unreadable policy does not prove that shadowing is disabled. powershellGUI does not start a service or change a firewall, registry or Group Policy setting.

For an administrator reviewing the target computer’s policy, open **Computer Configuration → Administrative Templates → Windows Components → Remote Desktop Services → Remote Desktop Session Host → Connections → Set rules for remote control of Remote Desktop Services user sessions**. Use **Full Control with user's permission** to support both buttons. The **View Session with user's permission** setting restricts access to viewing. The helper also needs shadowing rights on the destination. Check your organization’s Remote Desktop shadowing firewall rule if Windows reports a connectivity error.

### Verify with a consenting colleague

Test on an approved workstation. First have the user decline View Only and confirm no desktop appears. Request View Only again and confirm that approval permits viewing without input. Close the window. Request Assist and confirm that approval permits keyboard and mouse input. Close the shadow window and confirm the user remains signed in. If a prompt fails to appear, close the client and have the administrator review the effective target policy.

[Microsoft Remote Desktop client options](https://learn.microsoft.com/en-us/windows-server/administration/windows-commands/mstsc) · [Remote Desktop Services policies](https://learn.microsoft.com/en-us/windows/client-management/mdm/policy-csp-admx-terminalserver)

## IP addresses and signed-in users

Open **AD computers**. As you browse, powershellGUI retrieves information for the rows on screen. The IP address appears in its own column or underneath the computer name in narrow windows. Click the **Signed-in users** cell, including a status such as **Access denied**, to inspect all addresses, the computer's OU and any session details. Click the network indicator to recheck that row. Use Refresh or F5 to reload AD and clear the previous results.

- **IP address** comes from the computer's DNS name. powershellGUI displays IPv4 first when available, with other IPv4 and IPv6 addresses listed in the details window. DNS can be stale or return multiple addresses. The displayed address may not be the one Windows chooses for Remote Desktop. A resolved address remains visible when ping fails.
- **Signed-in users** comes from Windows Remote Desktop Services session information on the computer, using your current Windows account. powershellGUI lists named interactive sessions visible to you, with active sessions first. A +1 means one additional session and can belong to the same user. The details window includes domain-qualified usernames where available, session state, station name, session ID and the check time. An active session can be locked or idle. A disconnected session can still have open applications.
- **None visible** means that the query succeeded but Windows returned no named interactive sessions visible to your account. **Access denied**, **Timed out** and **Unavailable** mean that powershellGUI could not verify who is signed in. These results do not establish that the computer is unused.
- The remote Windows session query requires permission to query the sessions and access to the Windows session service. A successful ping is not required. The automatic query is limited to resolvable computer names under the selected DNS domain. It does not open an interactive desktop. For non-Windows machines the session lookup may be unavailable.
- powershellGUI starts up to three short-lived helper instances of its own executable to perform Windows session queries, each with an eight-second query deadline. Results stay in application memory. The directory view does not save an IP or username history, change permissions, log anyone off or disconnect existing sessions. Treat any sign-in prompt from the Windows RDP client as a separate step.
- Session information is a snapshot. Recheck before connecting if the result may be stale. Close and reopen the details window for the latest values.

## Reading the Network column

- **Green · Online** means the computer replied to ping. Hover over the indicator to see the round-trip time and when the check ran.
- **Red · No reply** means two ping attempts got no reply. A computer may be offline, unreachable from this PC or blocking ping. Remote Desktop can still work.
- **Gray · Unknown** means powershellGUI could not perform the check, for example because of DNS or local permissions. **Pending** and **Checking** are temporary states.

Click any available network status to recheck that computer without opening an RDP window. **Connect** remains available for computers with valid names regardless of ping results. Ping does not test RDP access, sign-in permissions or the computer's power state. AD Enabled and Disabled refer only to the directory account.

Visible computer rows are checked automatically as you scroll or filter the list. While the directory is open and powershellGUI is not minimized, checks older than one minute are renewed for visible rows. powershellGUI runs up to four checks at a time, with up to two ICMP echo requests per check and a 1.2-second timeout per request. DNS lookup can take additional time. Refresh or F5 reloads the directory and resets all network results. No firewall settings are changed. If every row shows Unknown, hover over the status and check that this PC can resolve the computer names and send ping requests.

## Using the directory

- Search by name, DNS name, operating system or OU. Ctrl+F focuses search. Escape clears it. Select a column heading to sort. Server and workstation filters use operating-system text from AD. All systems includes unknown values.
- Enabled and Disabled describe the AD computer account. They do not indicate power state or RDP availability. Disabled accounts are visible unless you select **Enabled only**.
- powershellGUI prefers the DNS name stored in AD. When missing, it tries the computer account name and DNS domain, marking the result as inferred. Check the displayed name before connecting. A row with no usable DNS name cannot launch RDP. Use **Enter a host** to supply an address manually.
- **Refresh** or F5 reloads the directory. The inventory remains in memory only. Changing the target clears old rows, selections and searches. If a read fails, powershellGUI displays the error instead of sample or stale results.
- If DNS fails, connect to the domain network or VPN, verify that this PC can resolve the controller and check **Edit target**. Click **Refresh** to retry. No directory, firewall or Remote Desktop settings are changed by the directory view.

The interface, command library and assistant require no cloud connection or API key. Directory and remote tasks use the network you select. Your own scripts can access other systems, including the internet, according to their content and permissions.

## Find and run a command

Click a play icon to run a query. A chevron opens a form. Amber icons indicate a review step. Right-click a built-in task to preview the template without running it. A star pins or unpins it in Quick access. Use Ctrl+F to search for tasks or cmdlets.

**Ask offline** ranks built-in tasks locally using keywords, common phrases and synonyms. It cannot invent scripts or choose a target for you. Type the task without private values. Choose a suggestion, enter any requested details, and review the command before approving. If nothing matches, cancel or search All commands.

| Try typing | Suggested action |
| --- | --- |
| Show locked out accounts | Locked accounts |
| Which groups does a user belong to | User memberships |
| Reset user password | Reset password |
| Add user to group | Add to group |
| Link a GPO to an OU | Link GPO to OU |
| Back up all GPOs | Back up all GPOs |
| Restart print spooler | Restart service |

## Manage accounts

- **Create user** takes a logon name, full name and OU distinguished name. Copy the OU from **Computers & OUs → Organizational units**. The new account starts disabled, with the target domain as the UPN suffix. Review the result, set the password, then enable the account separately.
- **Reset password** opens two masked fields at review. Enter the new password twice. powershellGUI passes it to the selected PowerShell engine through a redirected input pipe. The command preview and history show only the variable `$NewAccountPassword`. A copied reset command needs a SecureString supplied separately. Resetting does not automatically enable or unlock the account or set a change-at-logon requirement.
- **Enable user**, **Disable user** and **Update user email** operate on the exact logon name. The email action updates the AD mail attribute only.
- **Add to group** and **Remove from group** require the exact user and group logon names. Review both before confirming. Read the resulting direct membership state in the output.
- **Unlock user** remains under **Users & groups**. Verify the user's identity and your delegated permissions before making any change.

## Manage GPOs

- **Create GPO** creates a new unlinked policy.
- **Link GPO to OU** creates an enabled, non-enforced link. Check the OU carefully. The scope may include child OUs. Review effective links with **OU inheritance**.
- **Back up GPO** and **Back up all GPOs** create separate local folders under `%LOCALAPPDATA%\powershellGUI\GPO-Backups`. Record the folder shown in output and verify that the requested policies were backed up. Protect backups according to your organization's rules.

## Remote Desktop

Under **Servers & services**, click **Remote Desktop**, type the name or IPv4 address of the authorized Windows computer and select **Connect**. Sign in through the Windows client. The status **Launched** refers to the client starting. It cannot verify whether you logged in. No credentials are collected by powershellGUI. A star pins the task to Quick access.

For example, the equivalent command for the file server is `mstsc.exe /v:APP-01.example.invalid /prompt`. Remote Desktop must already be enabled, the host reachable and your account allowed to sign in. This command does not enable remote access or change any firewall rule.

## Servers & services

Enter `localhost` for this computer or the target Windows computer's DNS name. This field is separate from the domain controller shown at the top. Remote tasks use PowerShell remoting with your current credentials. The remote endpoint determines which engine runs the remote script block. powershellGUI does not enable remoting or alter firewall settings.

Use **List services** to identify the exact service name, such as `Spooler`. Start, stop and restart require confirmation. They do not force dependent services to stop. Verify service state afterward, particularly after a timeout. Server overview, disk space and recent system errors are read-only queries.

## Save a custom button

1. Click **+ Button** and enter a unique title such as *Print spooler status*.
2. Enter a trusted, noninteractive command for the selected engine, for example `Get-Service -Name Spooler`.
3. Click **Save button**. The script is saved without running it. It appears in **My buttons** and Quick access.
4. Click the new button, review its full script, then approve. Right-click the button to preview, edit or delete it.

Custom scripts run with your current rights and may make changes. They do not automatically use the displayed domain target. Do not include credentials, access tokens or other secrets. Scripts are stored as plain XML in `%LOCALAPPDATA%\powershellGUI\buttons.xml`. The offline assistant excludes custom scripts. Script length is limited to 10,000 characters. The PowerShell wrapper is noninteractive and the Windows command-line length limit also applies.

## Output and privacy

- Drag the divider, expand the output or use Escape to restore it. **Copy command** and **Copy** copy separate content. **Save** writes the current output to a UTF-8 text file. Review directory data before sharing.
- The 20 most recent results stay in memory until exit. Windows or organizational auditing may independently record commands. Saved target and favorite names are in `%LOCALAPPDATA%\powershellGUI\preferences.txt`.
- Output is capped at two million characters per stream. Normal tasks time out after 100 seconds. Built-in policy backups have 20 minutes. Stop and timeout end the PowerShell process. Changes submitted to another system may still complete. Verify the current state before retrying.

## Source and verification

Assistance.cs checks the active session and builds the RDP shadow request. AssistChecks.cs reads the shadowing policy on demand. Tests intercept the client before launch and check the exact command for each mode.

Extract the archive into a writable folder and run **build.cmd** to compile the executable. It uses the .NET Framework 64-bit C# compiler and local WPF libraries. No package downloads are required. Main.xaml and powershellGUI.cs provide the dashboard. Commands.cs and Admin.cs define the tasks. ConsoleTools.cs contains review and storage. Assistant.cs implements local matching. DirectoryView.cs performs the paged LDAP read and opens the Windows Remote Desktop client. Reachability.cs handles DNS, network indicators and the refresh timer. Sessions.cs handles Windows session queries, the helper process and the details dialog. UserLookup.cs matches account names and routes each Connect button to the matching computer.

**test.cmd** rebuilds, tests the dashboard and custom button storage, checks 21 example requests, verifies the private input channel with synthetic data, and attempts local service enumeration and a DNS check for the configured controller. It also tests the directory screen with 1,257 synthetic computers, simulates network replies, timeouts and errors, verifies the manual refresh button and checks bare and domain-qualified names, filtered and off-screen results, cancellation and incomplete results. It intercepts all test launches before the RDP client starts. Verify.ps1 checks all 53 commands in Windows PowerShell 5.1 and the 41 applicable commands in PowerShell 7 when installed. Tests also check engine selection, version-specific syntax, Unicode output, error handling and preference lookup. Simulate.ps1 substitutes local stubs for 14 change workflows, including password reset, membership, policies and services. Run tests only in a clean extracted source directory. Windows PowerShell script execution policy applies.

The test suite reads the compiled Windows manifest and verifies the required administrator level. From a standard test process it confirms that Windows blocks a direct launch without elevation. From an already elevated test process it compares direct and helper-based local session queries without logging names. Simulated tests cover multiple addresses, multiple active users, disconnected sessions, changed session identities, access denials, missing policy data and computers that block ping. Live client approval and elevated domain access need an authorized test environment.

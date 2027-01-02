# MailWorkerServiceApp

MailWorkerServiceApp is a Worker Service application I developed using .NET 10. When a new file arrives in a folder, the application sends it as an attachment via Gmail. It also periodically summarizes how many files have been processed, how many have failed, and how long the service has been running.

The application runs from the console or as a Windows Service. You can test the file workflow in the `MailTest` environment without enabling actual email delivery.

## The difference between a Background Job and a Worker

In this project, a **Background Job** represents the work to be done for a single file. For example, a job is created when `report.txt` arrives in the folder. `JobProcessorService` retrieves the file from the queue, completes the delivery attempt, and archives the file based on the result.

A **Worker** is a background service that runs for as long as the application is running. `SummaryMailWorker` reads the counters every 5 minutes and prepares a summary. Even if no files arrive during that period, it reports `0` successes and `0` failures. `JobProcessorService`, which consumes file jobs, is also a Worker. What distinguishes the two workflows is what triggers them.

## How does the application work?

1. [FolderWatcherService](Files/FolderWatcherService.cs) monitors the `Inbox` folder using `FileSystemWatcher`. It rescans the folder at startup and every 10 seconds.
2. [BackgroundJobQueue](Jobs/BackgroundJobQueue.cs) stores file paths in a bounded `Channel<FileJob>`. It does not accept the same path again until the job is complete. If the queue is full, the file stays in `Inbox` and is reevaluated on the next scan.
3. [FileWorkflow](Files/FileWorkflow.cs) compares the file size and last write time at 500-millisecond intervals. If it can open the file with exclusive access, it moves the file under `Processing` with a unique job ID. If the file is still in use after three quick attempts, it moves on to the next job.
4. [FileDeliveryService](Processing/FileDeliveryService.cs) adds the file name, size, and creation time in UTC to the email body. [SmtpMailSender](Mail/SmtpMailSender.cs) sends the file using MailKit. For transient SMTP errors, it retries after the initial attempt, waiting 2, 4, and 8 seconds before successive retries.
5. [ProcessingStatistics](Processing/ProcessingStatistics.cs) counts confirmed delivery outcomes. [SummaryMailWorker](Summary/SummaryMailWorker.cs) reads and resets the counters together at the end of each period and sends a summary without attachments. The next email shows the counts from a rejected summary as a separate period.

## Installation

Windows and the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) are required. Run the following commands in PowerShell. Installing the Windows Service requires administrator privileges.

```powershell
git clone https://github.com/ahmetkamac16/MailWorkerServiceApp.git
Set-Location MailWorkerServiceApp
dotnet build MailWorkerServiceApp.csproj
```

### Settings

The table below lists the default values in [appsettings.json](appsettings.json). [Program.cs](Program.cs) reads the settings through `IOptions<T>` and validates them at startup.

| Setting | Default value | Purpose |
| --- | --- | --- |
| `Watcher:RootPath` | `C:\MailWorker` | Root directory for job folders |
| `Watcher:QueueCapacity` | `100` | Number of jobs that can wait in the queue |
| `Summary:IntervalMinutes` | `5` | Summary interval |
| `Smtp:Host` | `smtp.gmail.com` | Gmail SMTP server |
| `Smtp:Port` | `587` | STARTTLS connection port |
| `Serilog:WriteTo:1:Args:path` | `C:\MailWorker\Logs\mailworker-.log` | Absolute path to the daily log files |

Actual email delivery requires `Smtp:Enabled=true`. If this setting is omitted, files remain in the `Ready` state. Check the files in `Inbox` and `Processing` before enabling actual delivery. Pending `Ready` jobs may be sent at startup.

The log path is independent of the `Watcher:RootPath` setting. Do not run two instances of the application that use the same log file at the same time.

### Testing without Gmail

Run the following command from the project root. The test sender uses a new temporary folder and does not send real emails.

```powershell
$env:DOTNET_ENVIRONMENT = 'MailTest'
dotnet run --project MailWorkerServiceApp.csproj --no-launch-profile -- --Summary:IntervalMinutes=1
```

Place three files in the folder shown on the `Watching inbox` line in the console.

| File | Test result | Final file location |
| --- | --- | --- |
| `report.txt` | `Accepted` | `Processed\<JobId>\Sent\report.txt` |
| `failed.txt` | `Rejected` | `Failed\<JobId>\Failed\failed.txt` |
| `unknown.txt` | `Unknown` | `Processing\<JobId>\Sending\unknown.txt` |

If all three files are processed within the first minute, the first summary should show `Processed: 1` and `Failed: 1`. The unknown result is not added to either counter. Stop the application with `Ctrl+C`.

### Sending emails via Gmail in the development environment

Enable 2-Step Verification for your Google Account and create an [app password](https://myaccount.google.com/apppasswords). Use separate app passwords for development and the Windows Service. Do not add passwords to source code, configuration files, or Git history.

The project already contains `UserSecretsId`. The following commands use the same Gmail address for both the sender and the recipient in the first test. They prompt you for the password with input hidden and save it to User Secrets without writing it to the command line.

```powershell
& {
    $gmail = (Read-Host 'Your Gmail address').Trim()
    $secret = Read-Host 'Your Gmail app password for development' -AsSecureString
    $password = [System.Net.NetworkCredential]::new('', $secret).Password -replace '\s', ''

    @{
        'Smtp:SenderEmail' = $gmail
        'Smtp:RecipientEmail' = $gmail
        'Smtp:Password' = $password
    } | ConvertTo-Json -Compress | dotnet user-secrets set --project MailWorkerServiceApp.csproj
}
```

In the development environment, User Secrets are stored in the user profile and are not encrypted. Start the first actual delivery test with an empty test folder.

```powershell
$env:DOTNET_ENVIRONMENT = 'Development'
$testRoot = Join-Path ([IO.Path]::GetTempPath()) ([guid]::NewGuid().ToString('N'))
dotnet run --project MailWorkerServiceApp.csproj --no-launch-profile -- --Smtp:Enabled=true "--Watcher:RootPath=$testRoot"
```

Place a text file in the `Inbox` folder shown in the console. Check the attachment in the email you receive and the `Processed` folder. When the test is complete, stop the application with `Ctrl+C`.

## Windows Service installation

In this example, the application is installed in `C:\Program Files\MailWorkerServiceApp`. The service runs under the `LocalService` account and uses a separate workspace under `C:\MailWorker\ServiceTest`.

### 1. Publish and copy the files

Publish for Windows x64 from the project root. This build uses the .NET 10 runtime installed on the computer.

```powershell
dotnet publish MailWorkerServiceApp.csproj -c Release -r win-x64 --self-contained false -o ./bin/service-publish
```

Open **PowerShell as an administrator** in the project root. The following example is for a first-time installation. If an installation already exists, check the service status and the existing files first.

```powershell
$publishPath = (Resolve-Path .\bin\service-publish).Path
$installPath = 'C:\Program Files\MailWorkerServiceApp'
$testRoot = 'C:\MailWorker\ServiceTest'

New-Item -ItemType Directory -Path $installPath -ErrorAction Stop
New-Item -ItemType Directory -Path $testRoot -ErrorAction Stop
New-Item -ItemType Directory -Path 'C:\MailWorker\Logs' -Force -ErrorAction Stop
Copy-Item -Path "$publishPath\*" -Destination $installPath -Recurse -ErrorAction Stop
Test-Path -LiteralPath "$installPath\MailWorkerServiceApp.exe"
```

### 2. Register the service and grant folder permissions

If `Test-Path` returns `True`, run the following `sc.exe create` command on a single line. `start= auto` makes the service start automatically with Windows. Do not start the service until you have finished configuring Gmail.

```powershell
sc.exe --% create MailWorkerServiceApp binPath= "\"C:\Program Files\MailWorkerServiceApp\MailWorkerServiceApp.exe\" --Watcher:RootPath=C:\MailWorker\ServiceTest" start= auto obj= "NT AUTHORITY\LocalService" DisplayName= "Mail Worker Service"
sc.exe qc MailWorkerServiceApp
```

Check the values of `BINARY_PATH_NAME`, `AUTO_START`, and `SERVICE_START_NAME`. Enable the service-specific identity and grant it Modify permission only on the working and log folders.

```powershell
sc.exe sidtype MailWorkerServiceApp unrestricted
icacls.exe 'C:\MailWorker\ServiceTest' /grant 'NT SERVICE\MailWorkerServiceApp:(OI)(CI)M'
icacls.exe 'C:\MailWorker\Logs' /grant 'NT SERVICE\MailWorkerServiceApp:(OI)(CI)M'
```

### 3. Restrict access to the service settings

The Windows Service does not use the development account's User Secrets settings. In this setup, environment variables are stored in the `Environment` value of the service registry key. The password is stored there in plain text. For this reason, first restrict access to `SYSTEM` and `Administrators` for this service's registry key only.

Run the following example in **Windows PowerShell 5.1** for the newly created service. This change also affects read permissions for other service settings under the same key.

```powershell
$subKey = 'SYSTEM\CurrentControlSet\Services\MailWorkerServiceApp'
$rights = [System.Security.AccessControl.RegistryRights]::ReadPermissions -bor
          [System.Security.AccessControl.RegistryRights]::ChangePermissions
$key = [Microsoft.Win32.Registry]::LocalMachine.OpenSubKey(
    $subKey, [Microsoft.Win32.RegistryKeyPermissionCheck]::ReadWriteSubTree, $rights
)

try {
    $originalAcl = $key.GetAccessControl()
    $acl = $key.GetAccessControl()
    $acl.SetAccessRuleProtection($true, $false)

    foreach ($sid in 'S-1-5-18', 'S-1-5-32-544') {
        $identity = [System.Security.Principal.SecurityIdentifier]::new($sid)
        $rule = [System.Security.AccessControl.RegistryAccessRule]::new(
            $identity, 'FullControl', 'ContainerInherit', 'None', 'Allow'
        )
        $acl.AddAccessRule($rule)
    }

    $key.SetAccessControl($acl)
    $verifiedAcl = $key.GetAccessControl()
    $verifiedAcl.AreAccessRulesProtected
    $verifiedAcl.Access | Format-Table IdentityReference, RegistryRights, IsInherited
}
finally {
    $key.Dispose()
}
```

The first output should be `True`. Continue if the table shows `FullControl` only for `NT AUTHORITY\SYSTEM` and `BUILTIN\Administrators`.

### 4. Add the Gmail settings to the service

Use the app password you created for the service. The following command prevents the existing `Environment` value from being overwritten and displays only the setting names during verification.

```powershell
& {
    $subKey = 'SYSTEM\CurrentControlSet\Services\MailWorkerServiceApp'
    $key = [Microsoft.Win32.Registry]::LocalMachine.OpenSubKey($subKey, $true)

    try {
        if ($key.GetValueNames() -contains 'Environment') {
            throw 'Environment already exists. Existing settings have been preserved.'
        }

        $gmail = (Read-Host 'Your Gmail address').Trim()
        $secret = Read-Host 'Your Gmail app password for the service' -AsSecureString
        $password = [System.Net.NetworkCredential]::new('', $secret).Password -replace '\s', ''

        if ($gmail -notmatch '^[^@\s]+@gmail\.com$' -or $password.Length -ne 16) {
            throw 'Check your Gmail address and app password.'
        }

        $settings = [string[]]@(
            "Smtp__SenderEmail=$gmail"
            "Smtp__RecipientEmail=$gmail"
            "Smtp__Password=$password"
            'Smtp__Enabled=true'
        )
        $key.SetValue('Environment', $settings, [Microsoft.Win32.RegistryValueKind]::MultiString)
        $key.GetValue('Environment') | ForEach-Object { ($_ -split '=', 2)[0] }
    }
    finally {
        $key.Dispose()
    }
}
```

### 5. Start, check, and stop the service

```powershell
sc.exe start MailWorkerServiceApp
(Get-Service -Name MailWorkerServiceApp).WaitForStatus('Running', [TimeSpan]::FromSeconds(30))
sc.exe query MailWorkerServiceApp
```

When you see the `4 RUNNING` status, place a test file in `C:\MailWorker\ServiceTest\Inbox`. Check the email attachment and the `Processed` folder. The summary for the period in which the file was processed should show `Processed: 1` and `Failed: 0`.

Use the following commands to stop the service.

```powershell
sc.exe stop MailWorkerServiceApp
(Get-Service -Name MailWorkerServiceApp).WaitForStatus('Stopped', [TimeSpan]::FromSeconds(30))
sc.exe query MailWorkerServiceApp
```

Email delivery stops when the service reaches the `1 STOPPED` state. The automatic startup setting is retained, so the service runs again the next time Windows starts. To restart it manually, repeat the startup commands above.

### 6. Remove the service

First, stop the service and verify the `1 STOPPED` status. Removing the service deletes its registration and environment variables. The application files, job folders, and logs remain on disk.

```powershell
sc.exe delete MailWorkerServiceApp
sc.exe query MailWorkerServiceApp
```

Once the service is completely removed, the query returns code `1060`, indicating that the service could not be found. If you no longer plan to use the service, revoke only the app password you created for this service in your [Google Account](https://myaccount.google.com/apppasswords).

## Restarts and error handling

The queue is kept in memory. [JobRecoveryService](Processing/JobRecoveryService.cs) scans the `Processing` folder at startup and handles each job according to its state on disk.

| State | Action on restart |
| --- | --- |
| `Ready` | Resumes delivery with the same job ID if delivery is enabled. |
| `Sent` | Moves the file under `Processed` without resending the email. |
| `Failed` | Moves the file under `Failed` without resending the email. |
| `Sending` | Leaves the file in place and logs a warning requesting a review. |

If the service shuts down immediately after the SMTP server accepts the email, the file may remain under `Sending`. In this case, check the sending history in Gmail and the logs for the relevant job before resending. Counters and pending summaries are kept in memory and are therefore reset on restart.

To test restarts without sending real emails, use the same `--MailTest:RunId=<32-character-GUID>` value on each run in the `MailTest` environment. With `--MailTest:PauseFileSend=true`, you can stop the service with `Ctrl+C` while the file is in the `Sending` state. On the next startup, remove the pause option and check that the file is not sent again.

## Logs

Serilog records startup and shutdown events, queued files, delivery results, and errors. The default file path is `C:\MailWorker\Logs\mailworker-YYYYMMDD.log`. Daily log files are not deleted automatically.

Use the following commands to view the last 30 log lines.

```powershell
$log = Get-ChildItem -LiteralPath 'C:\MailWorker\Logs' -Filter 'mailworker-*.log' -File |
    Sort-Object LastWriteTime -Descending |
    Select-Object -First 1
Get-Content -LiteralPath $log.FullName -Tail 30
```

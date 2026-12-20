# Tofu Memory Cleaner

A small Windows x64 utility for viewing RAM usage and process working sets.

## Use
Download **TofuMemoryCleaner.exe** from [Releases](../../releases/latest) and run it. Open Memory for the usage graph, Processes to inspect individual applications, and Options to configure startup and automatic cleanup. The app can stay in the notification area when the window closes. Right-click its tray icon and choose **Keluar** to exit.

## Update
Exit the tray app and replace the executable with the newest release. Keep the same path if you enabled startup at sign-in.

## Build
On Windows x64 with .NET Framework 4.x, run `.\build.ps1` in PowerShell. The script builds the executable beside Cleaner.cs. Run `.\TofuMemoryCleaner.exe --self-test` to check that the UI and memory counters initialize.

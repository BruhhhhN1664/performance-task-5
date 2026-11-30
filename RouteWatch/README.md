# RouteWatch (PT6 - repaired)

Pair members: ______________________ and ______________________   Section: ________

## Build, test, run
Requires Windows x64 and the .NET 10 SDK.

```powershell
Set-Location '<folder containing RouteWatch.sln>'
dotnet restore RouteWatch.sln
dotnet build RouteWatch.sln
dotnet test RouteWatch.sln          # TC-01 .. TC-08 (no live API needed)
dotnet run --project RouteWatch.Desktop
```

## Configure
`RouteWatch.Desktop/appsettings.json` (copied next to the exe on build/publish):
`ApiBaseAddress` (e.g. `http://127.0.0.1:5080`) and `DefaultBranch` (e.g. `BR-001`).
Both can also be edited in the window for the current session. A missing/invalid file shows a
warning in the status bar. Data is stored in `%LOCALAPPDATA%\RouteWatch-Student\shipments.db`.
(If you ran the unrepaired starter before, delete that file once: it may contain duplicates.)

## Publish (self-contained, Windows x64)
`.\Publish-WinX64.ps1`, or:
```powershell
dotnet publish .\RouteWatch.Desktop\RouteWatch.Desktop.csproj -c Release -r win-x64 --self-contained true -o .\publish\win-x64
```
Copy the whole `publish\win-x64` folder; run `RouteWatch.Desktop.exe`.

## Defects repaired
| # | File | Defect | Fix |
|---|------|--------|-----|
| 1 | ShipmentService.GetBranchAsync | returned every branch | filter `BranchCode == branch` |
| 2 | ShipmentService.RefreshAsync | every refresh inserted duplicates | upsert by (branch, tracking number); nothing deleted |
| 3 | ShipmentService.RefreshAsync | HTTP error status not detected | throw `HttpRequestException` before parsing |
| 4 | ShipmentService.RefreshAsync | invalid JSON returned 0 (reported as success) | throw `InvalidDataException` (also for non-JSON content type) |
| 5 | ShipmentDb | no uniqueness on branch + tracking | unique index |
| 6 | ShipmentReports.Summarize | In-transit count used "Delivered" | count "InTransit" |
| 7 | ShipmentReports.Csv | no CSV escaping | RFC 4180 quoting |
| 8 | App / MainViewModel | startup configuration warning overwritten by the first load; raw exception text | notice kept visible; friendlier failure messages that say no new data was retrieved |

## AI assistance acknowledgement
An AI assistant (Claude) helped diagnose the defects and draft the repairs and tests. We reviewed,
built, ran and verified them ourselves. (Edit this line to match what you actually did.)

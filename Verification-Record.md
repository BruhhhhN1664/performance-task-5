# RouteWatch PT6 - Test and Verification Record

Pair: ______________________ / ______________________     Date: __________
Machine: Windows x64, .NET SDK version: ________ (`dotnet --version`)

## Automated tests
Command: `dotnet test RouteWatch.sln`   Result line: Passed ___ / Failed ___ / Skipped ___

| ID | Test method | Result (Pass/Fail) | Notes |
|----|-------------|--------------------|-------|
| TC-01 | TC01_ValidApiResponse_IsStoredWithAllFields_AndWrongBranchIsRejected | | |
| TC-02 | TC02_HttpFailure_ReportsFailure_AndKeepsSavedRecords | | |
| TC-03 | TC03_InvalidJson_ReportsInvalidData_AndKeepsSavedRecords | | |
| TC-04 | TC04_Synchronization_IsIdempotent_UpdatesInPlace_AndNeverDeletes | | |
| TC-05 | TC05_BranchIsolation_QueriesFiltersAndSummariesStayInTheirBranch | | |
| TC-06 | TC06_FilterChangesDisplayedRows_ButSummaryStaysComplete | | |
| TC-07 | TC07_CsvExport_* (two tests) | | |
| TC-08 | TC08_SavedRecords_SurviveReopeningTheDatabase | | |

## MA-01 Responsive external operations
Steps: start `Start-HubLink.cmd`; Service address `http://127.0.0.1:5080`, branch `BR-001`; tick
"Use delay test (MA-01)"; Refresh; while waiting open the status dropdown / type in the boxes.
- Loading message shown during the ~10 s wait? ____
- Window stayed responsive? ____   Second refresh blocked while busy? ____
- Completion message correct? ____
- Unchecked the delay box afterwards? ____
Unavailable-service check (stop HubLink, Refresh): failure message = "______________"; saved records
still shown and not labelled as newly retrieved? ____
Result: Pass / Fail / Incomplete

## MA-02 Self-contained release
Publish command used: ______________________________________
- `RouteWatch.Desktop.exe` launched from outside Visual Studio (path: ________)? ____
- `appsettings.json` present in publish folder? ____  native files (e_sqlite3.dll, libSkiaSharp.dll,
  libHarfBuzzSharp.dll, av_libglesv2.dll) present? ____
- Load saved / Refresh / filter / Export CSV worked? ____
- Run on a machine without .NET runtime installed? Yes / No (state honestly)
Result: Pass / Fail / Incomplete

## Known incomplete work / remaining defects
______________________________________________

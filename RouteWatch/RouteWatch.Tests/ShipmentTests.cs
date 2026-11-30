using System.Net;
using System.Text;
using Microsoft.EntityFrameworkCore;
using RouteWatch.Core;
using RouteWatch.Desktop;
using Xunit;

namespace RouteWatch.Tests;

public sealed class ShipmentTests
{
    private const string Service = "http://hub.test";

    // ---------- helpers ----------
    private static async Task<TestEnvironment> NewEnvAsync()
    {
        var env = new TestEnvironment();
        await env.Service.InitializeAsync();
        return env;
    }

    private static async Task RefreshWith(TestEnvironment env, string fixture, string branch)
    {
        env.Handler.Status = HttpStatusCode.OK;
        env.Handler.Body = TestEnvironment.Fixture(fixture);
        await env.Service.RefreshAsync(Service, branch);
    }

    private static string[] Snapshot(IEnumerable<Shipment> rows) => rows
        .OrderBy(r => r.BranchCode, StringComparer.Ordinal).ThenBy(r => r.TrackingNumber, StringComparer.Ordinal)
        .Select(r => $"{r.Id}|{r.BranchCode}|{r.TrackingNumber}|{r.Origin}|{r.Destination}|{r.Status}|{r.LastUpdatedUtc:O}")
        .ToArray();

    private static async Task<List<Shipment>> AllRowsAsync(TestEnvironment env)
    {
        await using var db = new ShipmentDb(env.Options);
        return await db.Shipments.ToListAsync();
    }

    /// <summary>Minimal RFC 4180 parser so the CSV test never splits blindly on commas.</summary>
    private static List<string[]> ParseCsv(string text)
    {
        var rows = new List<string[]>(); var row = new List<string>(); var field = new StringBuilder();
        var quoted = false; var pending = false;
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (quoted)
            {
                if (c == '"') { if (i + 1 < text.Length && text[i + 1] == '"') { field.Append('"'); i++; } else quoted = false; }
                else field.Append(c);
            }
            else if (c == '"') { quoted = true; pending = true; }
            else if (c == ',') { row.Add(field.ToString()); field.Clear(); pending = true; }
            else if (c == '\r') { }
            else if (c == '\n') { row.Add(field.ToString()); field.Clear(); rows.Add(row.ToArray()); row.Clear(); pending = false; }
            else { field.Append(c); pending = true; }
        }
        if (pending || field.Length > 0 || row.Count > 0) { row.Add(field.ToString()); rows.Add(row.ToArray()); }
        return rows;
    }

    // ---------- TC-01 ----------
    [Fact]
    public async Task TC01_ValidApiResponse_IsStoredWithAllFields_AndWrongBranchIsRejected()
    {
        await using var env = await NewEnvAsync();
        await RefreshWith(env, "branch-001.json", "BR-001");

        Assert.Equal("/api/shipments", env.Handler.LastRequest!.AbsolutePath);
        Assert.Equal("?branchCode=BR-001", env.Handler.LastRequest.Query);

        var rows = await env.Service.GetBranchAsync("BR-001");
        Assert.Equal(2, rows.Count);
        var t1 = Assert.Single(rows, r => r.TrackingNumber == "TRACK-01");
        Assert.Equal("BR-001", t1.BranchCode);
        Assert.Equal("Cagayan de Oro", t1.Origin);
        Assert.Equal("Valencia", t1.Destination);
        Assert.Equal("Pending", t1.Status);
        Assert.Equal(DateTimeOffset.Parse("2026-11-10T08:30:00Z"), t1.LastUpdatedUtc);
        Assert.Equal(TimeSpan.Zero, t1.LastUpdatedUtc.Offset);
        var t2 = Assert.Single(rows, r => r.TrackingNumber == "TRACK-02");
        Assert.Equal("BR-001", t2.BranchCode);
        Assert.Equal("Depot, North", t2.Origin);
        Assert.Equal("Dock \"A\"", t2.Destination);
        Assert.Equal("InTransit", t2.Status);
        Assert.Equal(DateTimeOffset.Parse("2026-11-10T09:15:00Z"), t2.LastUpdatedUtc);

        // A response for a different branch is rejected and existing data is untouched.
        var before = Snapshot(await AllRowsAsync(env));
        env.Handler.Body = TestEnvironment.Fixture("branch-002.json");
        await Assert.ThrowsAsync<InvalidDataException>(() => env.Service.RefreshAsync(Service, "BR-001"));
        Assert.Equal(before, Snapshot(await AllRowsAsync(env)));
    }

    // ---------- TC-02 ----------
    [Fact]
    public async Task TC02_HttpFailure_ReportsFailure_AndKeepsSavedRecords()
    {
        await using var env = await NewEnvAsync();
        await RefreshWith(env, "branch-001.json", "BR-001");
        var before = Snapshot(await AllRowsAsync(env));
        Assert.Equal(2, before.Length);

        env.Handler.Status = HttpStatusCode.InternalServerError;
        env.Handler.Body = TestEnvironment.Fixture("empty-001.json"); // valid-looking empty payload
        await Assert.ThrowsAsync<HttpRequestException>(() => env.Service.RefreshAsync(Service, "BR-001"));

        Assert.Equal(before, Snapshot(await AllRowsAsync(env)));
    }

    // ---------- TC-03 ----------
    [Fact]
    public async Task TC03_InvalidJson_ReportsInvalidData_AndKeepsSavedRecords()
    {
        await using var env = await NewEnvAsync();
        await RefreshWith(env, "branch-001.json", "BR-001");
        var before = Snapshot(await AllRowsAsync(env));

        env.Handler.Status = HttpStatusCode.OK;
        env.Handler.Body = TestEnvironment.Fixture("invalid.json");
        await Assert.ThrowsAsync<InvalidDataException>(() => env.Service.RefreshAsync(Service, "BR-001"));

        Assert.Equal(before, Snapshot(await AllRowsAsync(env)));
    }

    // ---------- TC-04 ----------
    [Fact]
    public async Task TC04_Synchronization_IsIdempotent_UpdatesInPlace_AndNeverDeletes()
    {
        await using var env = await NewEnvAsync();

        await RefreshWith(env, "branch-001.json", "BR-001");
        await RefreshWith(env, "branch-001.json", "BR-001");
        var afterTwice = await AllRowsAsync(env);
        Assert.Equal(2, afterTwice.Count);
        Assert.Equal(afterTwice.Count, afterTwice.Select(r => (r.BranchCode, r.TrackingNumber)).Distinct().Count());
        var originalId = afterTwice.Single(r => r.TrackingNumber == "TRACK-01").Id;

        await RefreshWith(env, "branch-001-update.json", "BR-001");
        var afterUpdate = await AllRowsAsync(env);
        Assert.Equal(3, afterUpdate.Count);
        Assert.Equal(3, afterUpdate.Select(r => (r.BranchCode, r.TrackingNumber)).Distinct().Count());
        var t1 = Assert.Single(afterUpdate, r => r.TrackingNumber == "TRACK-01");
        Assert.Equal(originalId, t1.Id);                       // updated, not replaced by a duplicate
        Assert.Equal("Delivered", t1.Status);
        Assert.Equal(DateTimeOffset.Parse("2026-11-12T10:00:00Z"), t1.LastUpdatedUtc);
        var t2 = Assert.Single(afterUpdate, r => r.TrackingNumber == "TRACK-02");   // omitted but retained
        Assert.Equal("InTransit", t2.Status);
        Assert.Equal("Depot, North", t2.Origin);
        var t3 = Assert.Single(afterUpdate, r => r.TrackingNumber == "TRACK-03");   // newly inserted
        Assert.Equal("Exception", t3.Status);
        Assert.Equal("Iligan", t3.Origin);

        var before = Snapshot(afterUpdate);
        await RefreshWith(env, "empty-001.json", "BR-001");  // empty response deletes nothing
        Assert.Equal(before, Snapshot(await AllRowsAsync(env)));
    }

    // ---------- TC-05 ----------
    [Fact]
    public async Task TC05_BranchIsolation_QueriesFiltersAndSummariesStayInTheirBranch()
    {
        await using var env = await NewEnvAsync();
        await RefreshWith(env, "branch-001.json", "BR-001");
        await RefreshWith(env, "branch-002.json", "BR-002");

        var b1 = await env.Service.GetBranchAsync("BR-001");
        var b2 = await env.Service.GetBranchAsync("BR-002");

        Assert.Equal(new[] { "TRACK-01", "TRACK-02" }, b1.Select(r => r.TrackingNumber));
        Assert.All(b1, r => Assert.Equal("BR-001", r.BranchCode));
        Assert.Equal("Cagayan de Oro", b1.Single(r => r.TrackingNumber == "TRACK-01").Origin);

        var only = Assert.Single(b2);
        Assert.Equal("TRACK-01", only.TrackingNumber);
        Assert.Equal("BR-002", only.BranchCode);
        Assert.Equal("Davao", only.Origin);
        Assert.Equal("Tagum", only.Destination);
        Assert.Equal("Delivered", only.Status);

        Assert.Equal(new ShipmentSummary(2, 1, 1, 0, 0), ShipmentReports.Summarize(b1));
        Assert.Equal(new ShipmentSummary(1, 0, 0, 1, 0), ShipmentReports.Summarize(b2));
        Assert.Empty(ShipmentReports.Filter(b2, "InTransit"));
        Assert.Equal("TRACK-01", Assert.Single(ShipmentReports.Filter(b2, "Delivered")).TrackingNumber);
        Assert.Equal("TRACK-02", Assert.Single(ShipmentReports.Filter(b1, "InTransit")).TrackingNumber);
    }

    // ---------- TC-06 ----------
    [Fact]
    public async Task TC06_FilterChangesDisplayedRows_ButSummaryStaysComplete()
    {
        await using var env = await NewEnvAsync();
        await RefreshWith(env, "branch-001.json", "BR-001");
        var branch = await env.Service.GetBranchAsync("BR-001");

        // Core behaviour
        var filtered = ShipmentReports.Filter(branch, "InTransit");
        Assert.Equal("TRACK-02", Assert.Single(filtered).TrackingNumber);
        Assert.Equal(new ShipmentSummary(2, 1, 1, 0, 0), ShipmentReports.Summarize(branch));
        Assert.Equal(new[] { "TRACK-01", "TRACK-02" }, ShipmentReports.Filter(branch, "All").Select(r => r.TrackingNumber));

        // Same behaviour through the application's view model
        var vm = new MainViewModel(env.Service) { BranchCode = "BR-001" };
        await vm.LoadCommand.ExecuteAsync(null);
        Assert.Equal(2, vm.VisibleShipments.Count);
        Assert.Equal((2, 1, 1, 0, 0), (vm.TotalCount, vm.PendingCount, vm.InTransitCount, vm.DeliveredCount, vm.ExceptionCount));

        vm.SelectedStatus = "InTransit";
        Assert.Equal("TRACK-02", Assert.Single(vm.VisibleShipments).TrackingNumber);
        Assert.Equal(1, vm.VisibleCount);
        Assert.Equal((2, 1, 1, 0, 0), (vm.TotalCount, vm.PendingCount, vm.InTransitCount, vm.DeliveredCount, vm.ExceptionCount));

        vm.SelectedStatus = "All";
        Assert.Equal(new[] { "TRACK-01", "TRACK-02" }, vm.VisibleShipments.Select(r => r.TrackingNumber));
        Assert.Equal(2, vm.TotalCount);
    }

    // ---------- TC-07 ----------
    [Fact]
    public void TC07_CsvExport_HasHeaderAndEscapesSpecialCharacters()
    {
        var t1 = new DateTimeOffset(2026, 11, 10, 9, 15, 0, TimeSpan.Zero);
        var t2 = new DateTimeOffset(2026, 11, 11, 7, 5, 30, TimeSpan.Zero);
        var displayed = new[]
        {
            new Shipment { TrackingNumber = "TRACK-A", BranchCode = "BR-001", Origin = "Depot, North", Destination = "Dock \"A\"", Status = "InTransit", LastUpdatedUtc = t1 },
            new Shipment { TrackingNumber = "TRACK-B", BranchCode = "BR-001", Origin = "Line one\nLine two", Destination = "Plain", Status = "Delivered", LastUpdatedUtc = t2 },
        };

        var rows = ParseCsv(ShipmentReports.Csv(displayed));

        Assert.Equal(3, rows.Count);                                  // header + exactly the displayed rows
        Assert.Equal(new[] { "TrackingNumber", "Origin", "Destination", "Status", "LastUpdatedUtc" }, rows[0]);
        Assert.All(rows, r => Assert.Equal(5, r.Length));
        Assert.Equal("TRACK-A", rows[1][0]);
        Assert.Equal("Depot, North", rows[1][1]);
        Assert.Equal("Dock \"A\"", rows[1][2]);
        Assert.Equal("InTransit", rows[1][3]);
        Assert.Equal(t1, DateTimeOffset.Parse(rows[1][4], null, System.Globalization.DateTimeStyles.AssumeUniversal));
        Assert.EndsWith("Z", rows[1][4]);
        Assert.Equal("TRACK-B", rows[2][0]);
        Assert.Equal("Line one\nLine two", rows[2][1]);
        Assert.Equal("Plain", rows[2][2]);
        Assert.Equal("Delivered", rows[2][3]);
        Assert.Equal(t2, DateTimeOffset.Parse(rows[2][4], null, System.Globalization.DateTimeStyles.AssumeUniversal));
    }

    [Fact]
    public async Task TC07_CsvExport_OfFilteredStoredData_ContainsOnlyDisplayedRows()
    {
        await using var env = await NewEnvAsync();
        await RefreshWith(env, "branch-001.json", "BR-001");
        var displayed = ShipmentReports.Filter(await env.Service.GetBranchAsync("BR-001"), "InTransit");

        var rows = ParseCsv(ShipmentReports.Csv(displayed));

        Assert.Equal(2, rows.Count);
        Assert.Equal("TRACK-02", rows[1][0]);
        Assert.Equal("Depot, North", rows[1][1]);
        Assert.Equal("Dock \"A\"", rows[1][2]);
        Assert.Equal("InTransit", rows[1][3]);
        Assert.Equal(DateTimeOffset.Parse("2026-11-10T09:15:00Z"), DateTimeOffset.Parse(rows[1][4], null, System.Globalization.DateTimeStyles.AssumeUniversal));
    }

    // ---------- TC-08 ----------
    [Fact]
    public async Task TC08_SavedRecords_SurviveReopeningTheDatabase()
    {
        await using var env = await NewEnvAsync();
        await RefreshWith(env, "branch-001.json", "BR-001");

        // "Close" the first session: the service holds no open context, so open the same file again
        // through a brand-new service and a brand-new context.
        using var secondClient = new HttpClient(new FakeHttpHandler());
        var reopened = new ShipmentService(secondClient, env.Options);
        await reopened.InitializeAsync();   // must not wipe existing data
        var rows = await reopened.GetBranchAsync("BR-001");

        Assert.Equal(2, rows.Count);
        var t2 = Assert.Single(rows, r => r.TrackingNumber == "TRACK-02");
        Assert.Equal("BR-001", t2.BranchCode);
        Assert.Equal("Depot, North", t2.Origin);
        Assert.Equal("Dock \"A\"", t2.Destination);
        Assert.Equal("InTransit", t2.Status);
        Assert.Equal(DateTimeOffset.Parse("2026-11-10T09:15:00Z"), t2.LastUpdatedUtc);

        await using var db = new ShipmentDb(env.Options);
        Assert.Equal(2, await db.Shipments.CountAsync());
    }
}

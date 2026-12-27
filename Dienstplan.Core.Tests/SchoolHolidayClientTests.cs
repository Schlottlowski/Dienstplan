using System.Net;

namespace Dienstplan.Core.Tests;

public class SchoolHolidayClientTests
{
    private const string Json = """
        [{"startDate":"2025-12-22","endDate":"2026-01-05","type":"School","name":[{"language":"DE","text":"Weihnachtsferien"}]},
         {"startDate":"2026-02-16","endDate":"2026-02-20","name":[{"language":"EN","text":"Spring"},{"language":"DE","text":"Frühjahrsferien"}]},
         {"startDate":"2026-03-10","endDate":"2026-03-01","name":[{"language":"DE","text":"Kaputt"}]}]
        """;

    private sealed class FakeHandler(Func<HttpRequestMessage, Task<HttpResponseMessage>> respond) : HttpMessageHandler
    {
        public HttpRequestMessage? Request { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Request = request;
            return respond(request);
        }
    }

    private static FakeHandler Ok(string body) => new(_ => Task.FromResult(
        new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body) }));

    [Fact]
    public async Task ParsesGermanNamesAndSkipsInvalidEntriesAndSendsOnlyRegionAndRange()
    {
        var handler = Ok(Json);
        var (from, to) = SchoolHolidayClient.RangeFor(2026);

        var result = await new SchoolHolidayClient(handler).FetchAsync(from, to);

        Assert.True(result.IsSuccess);
        Assert.Equal(
            [new Holiday("Weihnachtsferien", new(2025, 12, 22), new(2026, 1, 5), false),
             new Holiday("Frühjahrsferien", new(2026, 2, 16), new(2026, 2, 20), false)],
            result.Holidays);
        var query = handler.Request!.RequestUri!.Query;
        Assert.Contains("subdivisionCode=DE-BY", query);
        Assert.Contains("validFrom=2026-01-01", query);
        Assert.Contains("validTo=2027-12-31", query);
    }

    [Fact]
    public async Task OfflineAndTimeoutAreReportedWithoutThrowing()
    {
        var offline = new FakeHandler(_ => throw new HttpRequestException("no network"));
        var timeout = new FakeHandler(_ => throw new TaskCanceledException());

        foreach (var handler in new[] { offline, timeout })
        {
            var result = await new SchoolHolidayClient(handler).FetchAsync(new(2026, 1, 1), new(2026, 12, 31));
            Assert.Equal(SchoolHolidayFetchStatus.Offline, result.Status);
            Assert.Empty(result.Holidays);
            Assert.Contains("manuell", result.Message);
        }
    }

    [Theory]
    [InlineData(HttpStatusCode.InternalServerError, "[]")]
    [InlineData(HttpStatusCode.OK, "<html>")]
    [InlineData(HttpStatusCode.OK, "[]")]
    public async Task ServerErrorGarbageAndEmptyAnswerFail(HttpStatusCode code, string body)
    {
        var handler = new FakeHandler(_ => Task.FromResult(
            new HttpResponseMessage(code) { Content = new StringContent(body) }));

        var result = await new SchoolHolidayClient(handler).FetchAsync(new(2026, 1, 1), new(2026, 12, 31));

        Assert.Equal(SchoolHolidayFetchStatus.Failed, result.Status);
        Assert.Empty(result.Holidays);
    }

    [Fact]
    public void YearChangeDetectsMissingYearAndKeepsOutOfRangeImports()
    {
        var existing = new[]
        {
            new Holiday("Sommerferien", new(2026, 8, 3), new(2026, 9, 14), false),
            new Holiday("Eigener Tag", new(2027, 5, 5), new(2027, 5, 5), true),
            new Holiday("Altferien", new(2024, 8, 5), new(2024, 9, 16), false)
        };

        Assert.True(SchoolHolidayClient.HasHolidaysInYear(existing, 2026));
        Assert.False(SchoolHolidayClient.HasHolidaysInYear(existing, 2028));

        var fetched = new[] { new Holiday("Osterferien", new(2028, 4, 10), new(2028, 4, 21), false) };
        var merged = SchoolHolidayClient.MergeWithExisting(existing, fetched, new(2028, 1, 1), new(2029, 12, 31));

        Assert.Equal(["Altferien", "Sommerferien", "Osterferien"], merged.Select(h => h.Name));
    }
}

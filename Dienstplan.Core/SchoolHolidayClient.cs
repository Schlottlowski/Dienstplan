using System.Net.Http.Headers;
using System.Text.Json;

namespace Dienstplan.Core;

public enum SchoolHolidayFetchStatus
{
    Success,
    Offline,
    Failed
}

public sealed record SchoolHolidayFetchResult(
    SchoolHolidayFetchStatus Status,
    IReadOnlyList<Holiday> Holidays,
    string Message)
{
    public bool IsSuccess => Status == SchoolHolidayFetchStatus.Success;
}

// Ruft Schulferien (Bayern) von der OpenHolidays API ab (https://openholidaysapi.org).
// Es werden nur Region und Zeitraum übertragen, kein API-Key nötig.
public sealed class SchoolHolidayClient
{
    public const string DefaultBaseUrl = "https://openholidaysapi.org";
    public const string SubdivisionCode = "DE-BY";

    private readonly HttpClient _http;

    public SchoolHolidayClient(HttpMessageHandler? handler = null, TimeSpan? timeout = null)
    {
        _http = handler is null ? new HttpClient() : new HttpClient(handler, disposeHandler: false);
        _http.Timeout = timeout ?? TimeSpan.FromSeconds(10);
        _http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
    }

    public static (DateOnly From, DateOnly To) RangeFor(int year) => (new(year, 1, 1), new(year + 1, 12, 31));

    public static bool HasHolidaysInYear(IReadOnlyList<Holiday> holidays, int year)
        => holidays.Any(h => h.From.Year <= year && h.To.Year >= year);

    public async Task<SchoolHolidayFetchResult> FetchAsync(
        DateOnly from, DateOnly to, CancellationToken cancellationToken = default)
    {
        var url = $"{DefaultBaseUrl}/SchoolHolidays?countryIsoCode=DE&subdivisionCode={SubdivisionCode}" +
                  $"&languageIsoCode=DE&validFrom={from:yyyy-MM-dd}&validTo={to:yyyy-MM-dd}";
        try
        {
            using var response = await _http.GetAsync(url, cancellationToken);
            if (!response.IsSuccessStatusCode)
                return Fail(SchoolHolidayFetchStatus.Failed,
                    $"Der Ferien-Dienst antwortete mit Fehler {(int)response.StatusCode}.");

            var json = await response.Content.ReadAsStringAsync(cancellationToken);
            var holidays = Parse(json);
            return holidays.Count == 0
                ? Fail(SchoolHolidayFetchStatus.Failed, "Der Ferien-Dienst lieferte keine Ferien für den Zeitraum.")
                : new SchoolHolidayFetchResult(SchoolHolidayFetchStatus.Success, holidays, "");
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException)
        {
            return Fail(SchoolHolidayFetchStatus.Offline, "Zeitüberschreitung beim Abruf der Ferien (keine Internetverbindung?).");
        }
        catch (HttpRequestException)
        {
            return Fail(SchoolHolidayFetchStatus.Offline, "Keine Internetverbindung zum Ferien-Dienst.");
        }
        catch (JsonException)
        {
            return Fail(SchoolHolidayFetchStatus.Failed, "Die Antwort des Ferien-Dienstes konnte nicht gelesen werden.");
        }
    }

    private static SchoolHolidayFetchResult Fail(SchoolHolidayFetchStatus status, string message)
        => new(status, [], message + " Ferien können weiterhin manuell erfasst werden.");

    public static IReadOnlyList<Holiday> Parse(string json)
    {
        using var document = JsonDocument.Parse(json);
        if (document.RootElement.ValueKind != JsonValueKind.Array)
            throw new JsonException("Array erwartet.");

        var result = new List<Holiday>();
        foreach (var item in document.RootElement.EnumerateArray())
        {
            if (!item.TryGetProperty("startDate", out var start) ||
                !item.TryGetProperty("endDate", out var end) ||
                !DateOnly.TryParse(start.GetString(), out var from) ||
                !DateOnly.TryParse(end.GetString(), out var to) ||
                to < from)
                continue;

            var name = PickName(item);
            if (name is not null)
                result.Add(new Holiday(name, from, to, Manual: false));
        }
        return result.OrderBy(h => h.From).ToList();
    }

    internal static string? PickName(JsonElement item)
    {
        if (!item.TryGetProperty("name", out var names) || names.ValueKind != JsonValueKind.Array)
            return null;
        string? fallback = null;
        foreach (var entry in names.EnumerateArray())
        {
            var text = entry.TryGetProperty("text", out var t) ? t.GetString() : null;
            if (string.IsNullOrWhiteSpace(text))
                continue;
            if (entry.TryGetProperty("language", out var l) &&
                string.Equals(l.GetString(), "DE", StringComparison.OrdinalIgnoreCase))
                return text.Trim();
            fallback ??= text.Trim();
        }
        return fallback;
    }

    // Bereits importierte Ferien außerhalb des abgerufenen Zeitraums bleiben erhalten,
    // da ReplaceImportedHolidays alle nicht manuellen Einträge ersetzt.
    public static IReadOnlyList<Holiday> MergeWithExisting(
        IReadOnlyList<Holiday> existing, IReadOnlyList<Holiday> fetched, DateOnly from, DateOnly to)
    {
        var keep = existing.Where(h => !h.Manual && (h.To < from || h.From > to));
        return keep.Concat(fetched).OrderBy(h => h.From).ToList();
    }
}

using System.Net.Http.Headers;
using System.Text.Json;

namespace Dienstplan.Core;

// Gesetzlicher Feiertag (ein Kalendertag). Getrennt von Holiday, das Schulferien (Zeiträume) abbildet.
public sealed record PublicHoliday(DateOnly Date, string Name);

// Feiertagszuschlag (Issue #28): Vollzeitkräfte erhalten pro Arbeitstag an Sonn- oder gesetzlichen Feiertagen
// einmalig 8 Stunden gutgeschrieben - auch bei mehreren Schichten und wenn Sonntag und Feiertag zusammenfallen.
public static class HolidayBonusPolicy
{
    // Zentraler Schalter: false deaktiviert die Funktion vollständig (keine Gutschrift, kein Online-Abruf
    // der Feiertage). Bewusst nur im Code, nicht in den Einstellungen.
    public static readonly bool Enabled = true;

    public const decimal BonusHours = 8m;

    // Sonntage gelten immer; gesetzliche Feiertage kommen aus der Datenbank (IPublicHolidayProvider).
    public static bool IsBonusDay(DateOnly date, IReadOnlySet<DateOnly> publicHolidays)
        => date.DayOfWeek == DayOfWeek.Sunday || publicHolidays.Contains(date);

    // Zuschlag für einen Mitarbeiter, der an diesem Tag arbeitet. Aushilfen erhalten keinen Zuschlag.
    public static decimal BonusFor(Employee employee, bool isBonusDay)
        => Enabled && isBonusDay && EmployeeDayAssignmentEditor.IsFullTime(employee) ? BonusHours : 0m;
}

// Quelle gesetzlicher Feiertage. Aktuell gibt es nur die OpenHolidays-Implementierung.
//
// Alternative "eigene Berechnung" (offline), falls die API später nicht mehr gewünscht ist:
//   1. Eine zweite Implementierung dieses Interfaces schreiben, die für ein Jahr die bayerischen Feiertage
//      berechnet: feste Termine (Neujahr 1.1., Heilige Drei Könige 6.1., Tag der Arbeit 1.5., Mariä Himmelfahrt 15.8.,
//      Tag der Deutschen Einheit 3.10., Allerheiligen 1.11., 25./26.12.) und Ostern-abhängige Termine
//      (Karfreitag = Ostern-2, Ostermontag = +1, Christi Himmelfahrt = +39, Pfingstmontag = +50,
//      Fronleichnam = +60; Ostersonntag per Gaußscher Osterformel).
//   2. In PublicHolidaySync.EnsureYearAsync den Provider austauschen (eine Zeile). Datenbank, HoursCalculator,
//      Excel-Export und UI bleiben unverändert, da sie nur die gespeicherten PublicHoliday-Einträge lesen.
//   3. Beim Ersatz entfällt der Netzwerkzugriff; der Fetch-Status (Offline/Failed) wird dann nicht mehr benötigt.
public interface IPublicHolidayProvider
{
    Task<PublicHolidayFetchResult> FetchAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken = default);
}

public sealed record PublicHolidayFetchResult(
    SchoolHolidayFetchStatus Status,
    IReadOnlyList<PublicHoliday> Holidays,
    string Message)
{
    public bool IsSuccess => Status == SchoolHolidayFetchStatus.Success;
}

// Ruft gesetzliche Feiertage (Bayern, allgemein) von der OpenHolidays API ab (https://openholidaysapi.org).
// Es werden nur Region und Zeitraum übertragen, kein API-Key nötig.
public sealed class OpenHolidaysPublicHolidayClient : IPublicHolidayProvider
{
    private readonly HttpClient _http;

    public OpenHolidaysPublicHolidayClient(HttpMessageHandler? handler = null, TimeSpan? timeout = null)
    {
        _http = handler is null ? new HttpClient() : new HttpClient(handler, disposeHandler: false);
        _http.Timeout = timeout ?? TimeSpan.FromSeconds(10);
        _http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
    }

    public async Task<PublicHolidayFetchResult> FetchAsync(
        DateOnly from, DateOnly to, CancellationToken cancellationToken = default)
    {
        var url = $"{SchoolHolidayClient.DefaultBaseUrl}/PublicHolidays?countryIsoCode=DE" +
                  $"&subdivisionCode={SchoolHolidayClient.SubdivisionCode}" +
                  $"&languageIsoCode=DE&validFrom={from:yyyy-MM-dd}&validTo={to:yyyy-MM-dd}";
        try
        {
            using var response = await _http.GetAsync(url, cancellationToken);
            if (!response.IsSuccessStatusCode)
                return Fail(SchoolHolidayFetchStatus.Failed,
                    $"Der Feiertags-Dienst antwortete mit Fehler {(int)response.StatusCode}.");

            var holidays = Parse(await response.Content.ReadAsStringAsync(cancellationToken));
            return holidays.Count == 0
                ? Fail(SchoolHolidayFetchStatus.Failed, "Der Feiertags-Dienst lieferte keine Feiertage für den Zeitraum.")
                : new PublicHolidayFetchResult(SchoolHolidayFetchStatus.Success, holidays, "");
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException)
        {
            return Fail(SchoolHolidayFetchStatus.Offline, "Zeitüberschreitung beim Abruf der Feiertage.");
        }
        catch (HttpRequestException)
        {
            return Fail(SchoolHolidayFetchStatus.Offline, "Keine Internetverbindung zum Feiertags-Dienst.");
        }
        catch (JsonException)
        {
            return Fail(SchoolHolidayFetchStatus.Failed, "Die Antwort des Feiertags-Dienstes konnte nicht gelesen werden.");
        }
    }

    private static PublicHolidayFetchResult Fail(SchoolHolidayFetchStatus status, string message)
        => new(status, [], message);

    // Übernommen werden bundesweite Feiertage und solche, die für ganz Bayern (DE-BY) gelten.
    // Lokale Feiertage (z. B. Augsburger Friedensfest, Subdivision DE-BY-AU) werden bewusst ignoriert.
    public static IReadOnlyList<PublicHoliday> Parse(string json)
    {
        using var document = JsonDocument.Parse(json);
        if (document.RootElement.ValueKind != JsonValueKind.Array)
            throw new JsonException("Array erwartet.");

        var result = new Dictionary<DateOnly, PublicHoliday>();
        foreach (var item in document.RootElement.EnumerateArray())
        {
            if (item.TryGetProperty("type", out var type) &&
                !string.Equals(type.GetString(), "Public", StringComparison.OrdinalIgnoreCase))
                continue;
            if (!AppliesToBavaria(item) ||
                !item.TryGetProperty("startDate", out var start) ||
                !item.TryGetProperty("endDate", out var end) ||
                !DateOnly.TryParse(start.GetString(), out var from) ||
                !DateOnly.TryParse(end.GetString(), out var to) ||
                to < from)
                continue;

            var name = SchoolHolidayClient.PickName(item) ?? "Feiertag";
            for (var date = from; date <= to; date = date.AddDays(1))
                result.TryAdd(date, new PublicHoliday(date, name));
        }
        return result.Values.OrderBy(h => h.Date).ToList();
    }

    private static bool AppliesToBavaria(JsonElement item)
    {
        if (item.TryGetProperty("nationwide", out var nationwide) && nationwide.ValueKind == JsonValueKind.True)
            return true;
        return item.TryGetProperty("subdivisions", out var subdivisions) &&
               subdivisions.ValueKind == JsonValueKind.Array &&
               subdivisions.EnumerateArray().Any(s =>
                   s.TryGetProperty("code", out var code) &&
                   string.Equals(code.GetString(), SchoolHolidayClient.SubdivisionCode, StringComparison.OrdinalIgnoreCase));
    }
}

// Lädt fehlende Feiertage still nach und speichert sie; ohne Netz bleibt die App unverändert nutzbar
// (dann entfällt der Zuschlag nur für Feiertage, nicht für Sonntage).
public static class PublicHolidaySync
{
    public static async Task<bool> EnsureYearAsync(
        AppDatabase database, int year, IPublicHolidayProvider? provider = null)
    {
        if (!HolidayBonusPolicy.Enabled)
            return false;

        var from = new DateOnly(year, 1, 1);
        var to = new DateOnly(year, 12, 31);
        if (database.LoadPublicHolidays(from, to).Count > 0)
            return false;

        provider ??= new OpenHolidaysPublicHolidayClient();
        var result = await provider.FetchAsync(from, to);
        if (!result.IsSuccess)
            return false;

        database.ReplacePublicHolidays(result.Holidays, from, to);
        return true;
    }
}

using System.Net.Mail;
using System.Text;

namespace Dienstplan.Core;

public sealed record OutlookDraft(
    IReadOnlyList<string> To,
    IReadOnlyList<string> Cc,
    string Subject,
    string Body,
    IReadOnlyList<string> EmployeesWithoutEmail);

public static class OutlookDraftBuilder
{
    private static readonly char[] Separators = { ';', ',', '\n', '\r' };

    public static OutlookDraft Build(
        IEnumerable<Employee> employees,
        IEnumerable<SpecialEvent> specialEvents,
        string ccRecipients,
        DateOnly from,
        DateOnly to,
        DateOnly today)
    {
        var activeEmployees = employees.Where(employee => employee.Active).OrderBy(employee => employee.Order).ToArray();
        var toList = Distinct(activeEmployees.Select(employee => employee.Email));
        var missing = activeEmployees
            .Where(employee => !IsValidAddress(employee.Email))
            .Select(employee => employee.Name)
            .ToArray();
        var ccList = Distinct(SplitAddresses(ccRecipients))
            .Where(address => !toList.Contains(address, StringComparer.OrdinalIgnoreCase))
            .ToArray();

        var events = specialEvents
            .Where(item => item.Date >= from && item.Date <= to)
            .OrderBy(item => item.Date)
            .ThenBy(item => item.StartTime ?? TimeSpan.Zero)
            .ToArray();

        var body = new StringBuilder();
        body.AppendLine("Hallo zusammen,");
        body.AppendLine();
        body.AppendLine($"anbei der Dienstplan für den Zeitraum {from:dd.MM.yyyy} bis {to:dd.MM.yyyy}.");
        body.AppendLine();
        if (events.Length == 0)
        {
            body.AppendLine("In diesem Zeitraum sind keine Sonderveranstaltungen eingetragen.");
        }
        else
        {
            body.AppendLine("Sonderveranstaltungen:");
            foreach (var item in events)
                body.AppendLine($"- {FormatEvent(item)}");
        }
        body.AppendLine();
        body.AppendLine("Viele Grüße");

        return new OutlookDraft(toList, ccList, $"Dienstplan {today:dd.MM.yyyy}", body.ToString(), missing);
    }

    public static IReadOnlyList<string> SplitAddresses(string? value)
        => (value ?? "").Split(Separators, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    private static string[] Distinct(IEnumerable<string> addresses)
        => addresses
            .Select(address => address.Trim())
            .Where(IsValidAddress)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

    private static bool IsValidAddress(string? address)
        => !string.IsNullOrWhiteSpace(address) &&
           MailAddress.TryCreate(address.Trim(), out var parsed) &&
           parsed.Address.Equals(address.Trim(), StringComparison.Ordinal);

    private static string FormatEvent(SpecialEvent item)
    {
        var parts = new List<string> { item.Date.ToString("ddd dd.MM.yyyy", System.Globalization.CultureInfo.GetCultureInfo("de-DE")) };
        if (item.StartTime is { } start)
            parts.Add($"{start:hh\\:mm} Uhr");
        var title = string.Join(", ", new[] { item.Kind, item.Cinema, item.Film35 }.Where(text => !string.IsNullOrWhiteSpace(text)));
        if (title.Length > 0)
            parts.Add(title);
        return string.Join(" – ", parts);
    }
}

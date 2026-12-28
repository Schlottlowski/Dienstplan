namespace Dienstplan.Core.Tests;

public class OutlookDraftBuilderTests
{
    private static readonly DateOnly From = new(2026, 1, 1);
    private static readonly DateOnly To = new(2026, 2, 28);

    [Fact]
    public void BuildsRecipientsSubjectAndEventList()
    {
        var employees = new[]
        {
            new Employee("1", "Anna", true, "", 1, "anna@example.test"),
            new Employee("2", "Ben", true, "", 2, "ANNA@example.test"),
            new Employee("3", "Cem", true, "", 3, "kaputt"),
            new Employee("4", "Dora", false, "", 4, "dora@example.test"),
            new Employee("5", "Eli", true, "", 5, "eli@example.test")
        };
        var events = new[]
        {
            new SpecialEvent { Date = new DateOnly(2026, 2, 3), StartTime = new TimeSpan(20, 0, 0), Kind = "Preview", Cinema = "Saal 1" },
            new SpecialEvent { Date = new DateOnly(2026, 3, 1), Kind = "Außerhalb" }
        };

        var draft = OutlookDraftBuilder.Build(
            employees, events, "hr@example.test; eli@example.test,, extra@example.test",
            From, To, new DateOnly(2026, 1, 5));

        Assert.Equal(new[] { "anna@example.test", "eli@example.test" }, draft.To);
        Assert.Equal(new[] { "hr@example.test", "extra@example.test" }, draft.Cc);
        Assert.Equal(new[] { "Cem" }, draft.EmployeesWithoutEmail);
        Assert.Equal("Dienstplan 05.01.2026", draft.Subject);
        Assert.Contains("20:00 Uhr – Preview, Saal 1", draft.Body);
        Assert.DoesNotContain("Außerhalb", draft.Body);
    }

    [Fact]
    public void BodyStatesWhenNoEventsExist()
    {
        var draft = OutlookDraftBuilder.Build(
            Array.Empty<Employee>(), Array.Empty<SpecialEvent>(), "", From, To, From);

        Assert.Empty(draft.To);
        Assert.Empty(draft.Cc);
        Assert.Contains("keine Sonderveranstaltungen", draft.Body);
    }
}

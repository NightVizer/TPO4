using SubscriptionService.Models;
using SubscriptionService.Services;

namespace SubscriptionService.Tests;

public class PaymentScheduleServiceTests
{
    private static readonly DateOnly Today = new(2026, 12, 8);
    private readonly PaymentScheduleService _service = new();

    [TestCase(0, new[] { "A", "Z" })]
    [TestCase(30, new[] { "A", "Z", "Middle", "End" })]
    [TestCase(365, new[] { "A", "Z", "Middle", "End", "Year" })]
    public void UpcomingIncludesBothBoundsAndSortsActiveSubscriptions(int days, string[] names)
    {
        Subscription[] subscriptions =
        [
            Due("End", 30), Due("Z", 0), Due("Past", -1), Due("Inactive", 0, false),
            Due("Middle", 5), Due("A", 0), Due("Year", 365), Due("Later", 366)
        ];

        var result = _service.GetUpcomingPayments(subscriptions, Today, days);

        Assert.That(result.Select(item => item.ServiceName), Is.EqualTo(names));
    }

    [TestCase(-1)]
    [TestCase(366)]
    public void UpcomingRejectsInvalidPeriod(int days)
    {
        Assert.That(() => _service.GetUpcomingPayments([], Today, days),
            Throws.TypeOf<ArgumentOutOfRangeException>().With.Property("ParamName").EqualTo("days"));
    }

    private static Subscription Due(string name, int daysFromToday, bool isActive = true) => new()
    {
        ServiceName = name,
        NextPaymentDate = Today.AddDays(daysFromToday),
        IsActive = isActive
    };
}

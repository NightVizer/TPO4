using SubscriptionService.Models;
using SubscriptionService.Services;

namespace SubscriptionService.Tests;

public class AnalyticsServiceTests
{
    private readonly AnalyticsService _service = new();

    [Test]
    public void ExpensesCombineActiveMonthlyAndYearlySubscriptions()
    {
        Subscription[] subscriptions =
        [
            new() { Price = 100.25m, BillingPeriod = "monthly" },
            new() { Price = 1200m, BillingPeriod = "yearly" },
            new() { Price = 500m, BillingPeriod = "monthly", IsActive = false }
        ];

        Assert.That(_service.CalculateMonthlyExpenses(subscriptions), Is.EqualTo(200.25m));
        Assert.That(_service.CalculateYearlyExpenses(subscriptions), Is.EqualTo(2403m));
    }

    [Test]
    public void EmptySubscriptionsHaveZeroExpenses()
    {
        Assert.That(_service.CalculateMonthlyExpenses([]), Is.Zero);
        Assert.That(_service.CalculateYearlyExpenses([]), Is.Zero);
    }

    [Test]
    public void MonthlyTotalIsRoundedAfterSummingAndMidpointsRoundUp()
    {
        Subscription[] subscriptions =
        [
            new() { Price = 0.03m, BillingPeriod = "yearly" },
            new() { Price = 0.03m, BillingPeriod = "yearly" }
        ];

        Assert.That(_service.CalculateMonthlyExpenses(subscriptions), Is.EqualTo(0.01m));
        Assert.That(_service.CalculateYearlyExpenses(subscriptions), Is.EqualTo(0.06m));
    }

    [Test]
    public void ExpensesIgnoreUnrecognizedBillingPeriods()
    {
        Subscription[] subscriptions = [new() { Price = 500m, BillingPeriod = "weekly" }];

        Assert.That(_service.CalculateMonthlyExpenses(subscriptions), Is.Zero);
        Assert.That(_service.CalculateYearlyExpenses(subscriptions), Is.Zero);
    }
}

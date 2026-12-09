
using SubscriptionService.Models;

namespace SubscriptionService.Services
{
    public class AnalyticsService
    {
        public decimal CalculateMonthlyExpenses(
            IEnumerable<Subscription> subscriptions)
        {
            decimal total = 0;

            foreach (var subscription in subscriptions)
            {
                if (!subscription.IsActive)
                    continue;

                if (subscription.BillingPeriod == "monthly")
                    total += subscription.Price;

                else if (subscription.BillingPeriod == "yearly")
                    total += subscription.Price / 12;
            }

            return Math.Round(total, 2,
                MidpointRounding.AwayFromZero);
        }

        public decimal CalculateYearlyExpenses(
            IEnumerable<Subscription> subscriptions)
        {
            decimal total = 0;

            foreach (var subscription in subscriptions)
            {
                if (!subscription.IsActive)
                    continue;

                if (subscription.BillingPeriod == "monthly")
                    total += subscription.Price * 12;

                else if (subscription.BillingPeriod == "yearly")
                    total += subscription.Price;
            }

            return Math.Round(total, 2,
                MidpointRounding.AwayFromZero);
        }
    }
}


using SubscriptionService.Models;

namespace SubscriptionService.Services
{
    public class PaymentScheduleService
    {
        public IEnumerable<Subscription> GetUpcomingPayments(
            IEnumerable<Subscription> subscriptions,
            DateOnly today,
            int days)
        {
            if (days < 0 || days > 365)
                throw new ArgumentOutOfRangeException(nameof(days));

            var endDate = today.AddDays(days);

            return subscriptions
                .Where(s => s.IsActive)
                .Where(s => s.NextPaymentDate >= today &&
                            s.NextPaymentDate <= endDate)
                .OrderBy(s => s.NextPaymentDate)
                .ThenBy(s => s.ServiceName)
                .ToList();
        }
    }
}

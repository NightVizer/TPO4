
using System;

namespace SubscriptionService.Models
{
    public class Subscription
    {
        public Guid Id { get; set; } = Guid.NewGuid();

        public Guid UserId { get; set; }

        public string ServiceName { get; set; } = string.Empty;

        public decimal Price { get; set; }

        public string Currency { get; set; } = "RUB";

        public string BillingPeriod { get; set; } = "monthly";

        public DateOnly NextPaymentDate { get; set; }

        public bool IsActive { get; set; } = true;

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    }
}

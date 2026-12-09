
using System;

namespace SubscriptionService.Models
{
    public class Payment
    {
        public Guid Id { get; set; } = Guid.NewGuid();

        public Guid UserId { get; set; }

        public Guid SubscriptionId { get; set; }

        public decimal Amount { get; set; }

        public string Currency { get; set; } = "RUB";

        public DateTime PaymentDate { get; set; } = DateTime.UtcNow;

        public string Status { get; set; } = "completed";
    }
}

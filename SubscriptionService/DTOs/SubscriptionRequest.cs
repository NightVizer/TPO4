
using System;
using System.ComponentModel.DataAnnotations;

namespace SubscriptionService.DTOs
{
    public class SubscriptionRequest
    {
        [Required(ErrorMessage = "Service name is required")]
        [StringLength(100, MinimumLength = 1)]
        public string ServiceName { get; set; } = string.Empty;


        [Range(0.01, 999999999.99,
            ErrorMessage = "Price must be greater than zero")]
        public decimal Price { get; set; }


        [Required]
        [RegularExpression("RUB",
            ErrorMessage = "Only RUB is supported")]
        public string Currency { get; set; } = "RUB";

        [Required]
        [RegularExpression("monthly|yearly",
            ErrorMessage = "Billing period must be monthly or yearly")]
        public string BillingPeriod { get; set; } = "monthly";

        public DateOnly NextPaymentDate { get; set; }

        public bool IsActive { get; set; } = true;
    }
}

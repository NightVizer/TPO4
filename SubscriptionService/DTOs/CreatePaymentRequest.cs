
using System.ComponentModel.DataAnnotations;

namespace SubscriptionService.DTOs
{
    public class CreatePaymentRequest
    {
        [Required]
        public Guid? SubscriptionId { get; set; }

        [Required]
        public decimal? Amount { get; set; }
    }
}

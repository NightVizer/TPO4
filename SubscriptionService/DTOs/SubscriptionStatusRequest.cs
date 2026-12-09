
using System.ComponentModel.DataAnnotations;

namespace SubscriptionService.DTOs
{
    public class SubscriptionStatusRequest
    {
        [Required]
        public bool? IsActive { get; set; }
    }
}

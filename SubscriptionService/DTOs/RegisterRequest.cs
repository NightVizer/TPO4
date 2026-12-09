
using System.ComponentModel.DataAnnotations;

namespace SubscriptionService.DTOs
{
    public class RegisterRequest
    {
        [Required(ErrorMessage = "Email is required")]
        [EmailAddress(ErrorMessage = "Invalid email format")]
        public string Email { get; set; } = string.Empty;

        [Required(ErrorMessage = "Password is required")]
        [MinLength(8, ErrorMessage = "Password must contain at least 8 characters")]
        [MaxLength(128)]
        public string Password { get; set; } = string.Empty;
    }
}


using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SubscriptionService.Data;
using SubscriptionService.Services;
using System.Security.Claims;

namespace SubscriptionService.Controllers
{
    [ApiController]
    [Authorize]
    [Route("api/analytics")]
    public class AnalyticsController : ControllerBase
    {
        private readonly AppDbContext _context;
        private readonly AnalyticsService _analyticsService;

        public AnalyticsController(
            AppDbContext context,
            AnalyticsService analyticsService)
        {
            _context = context;
            _analyticsService = analyticsService;
        }

        [HttpGet("expenses")]
        public async Task<IActionResult> GetExpenses()
        {
            var userIdValue =
                User.FindFirstValue(ClaimTypes.NameIdentifier);

            if (!Guid.TryParse(userIdValue, out var userId))
                return Unauthorized();

            var subscriptions = await _context.Subscriptions
                .AsNoTracking()
                .Where(s => s.UserId == userId)
                .ToListAsync();

            var monthly = _analyticsService
                .CalculateMonthlyExpenses(subscriptions);

            var yearly = _analyticsService
                .CalculateYearlyExpenses(subscriptions);

            return Ok(new
            {
                monthlyExpenses = monthly,
                yearlyExpenses = yearly,
                currency = "RUB",
                activeSubscriptions = subscriptions.Count(s => s.IsActive)
            });
        }
    }
}

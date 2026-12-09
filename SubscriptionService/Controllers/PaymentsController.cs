
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SubscriptionService.Data;
using SubscriptionService.Services;
using System.Security.Claims;
using SubscriptionService.DTOs;
using SubscriptionService.Models;

namespace SubscriptionService.Controllers
{
    [ApiController]
    [Authorize]
    [Route("api/payments")]
    public class PaymentsController : ControllerBase
    {
        private readonly AppDbContext _context;
        private readonly PaymentScheduleService _scheduleService;

        public PaymentsController(
            AppDbContext context,
            PaymentScheduleService scheduleService)
        {
            _context = context;
            _scheduleService = scheduleService;
        }

        [HttpGet("upcoming")]
        public async Task<IActionResult> GetUpcoming(
            [FromQuery] int days = 30)
        {
            var userIdValue =
                User.FindFirstValue(ClaimTypes.NameIdentifier);

            if (!Guid.TryParse(userIdValue, out var userId))
                return Unauthorized();

            if (days < 0 || days > 365)
                return BadRequest(new
                {
                    message = "Days must be between 0 and 365"
                });

            var subscriptions = await _context.Subscriptions
                .AsNoTracking()
                .Where(s => s.UserId == userId)
                .ToListAsync();

            var today = DateOnly.FromDateTime(DateTime.UtcNow);

            var upcoming = _scheduleService.GetUpcomingPayments(
                subscriptions, today, days);

            return Ok(upcoming.Select(s => new
            {
                subscriptionId = s.Id,
                serviceName = s.ServiceName,
                amount = s.Price,
                currency = s.Currency,
                paymentDate = s.NextPaymentDate
            }));
        }


        [HttpGet("history")]
        public async Task<IActionResult> GetHistory()
        {
            var userIdValue =
                User.FindFirstValue(ClaimTypes.NameIdentifier);

            if (!Guid.TryParse(userIdValue, out var userId))
                return Unauthorized();

            var payments = await _context.Payments
                .AsNoTracking()
                .Where(p => p.UserId == userId)
                .OrderByDescending(p => p.PaymentDate)
                .Select(p => new
                {
                    p.Id,
                    p.SubscriptionId,
                    p.Amount,
                    p.Currency,
                    p.PaymentDate,
                    p.Status
                })
                .ToListAsync();

            return Ok(payments);
        }


        [HttpPost]
        public async Task<IActionResult> CreatePayment(
            [FromBody] CreatePaymentRequest request)
        {
            var userIdValue =
                User.FindFirstValue(ClaimTypes.NameIdentifier);

            if (!Guid.TryParse(userIdValue, out var userId))
                return Unauthorized();

            var subscription = await _context.Subscriptions
                .FirstOrDefaultAsync(s =>
                    s.Id == request.SubscriptionId &&
                    s.UserId == userId);

            if (subscription == null)
                return NotFound(new
                {
                    message = "Subscription not found"
                });

            if (request.Amount is null ||
                request.Amount <= 0 ||
                decimal.Round(request.Amount.Value, 2) != request.Amount.Value)
            {
                return BadRequest(new
                {
                    message = "Amount must be positive and have at most 2 decimal places"
                });
            }

            var payment = new Payment
            {
                UserId = userId,
                SubscriptionId = subscription.Id,
                Amount = request.Amount.Value,
                Currency = subscription.Currency,
                PaymentDate = DateTime.UtcNow,
                Status = "completed"
            };

            _context.Payments.Add(payment);
            await _context.SaveChangesAsync();

            return StatusCode(201, new
            {
                payment.Id,
                payment.SubscriptionId,
                payment.Amount,
                payment.Currency,
                payment.PaymentDate,
                payment.Status
            });
        }


    }
}

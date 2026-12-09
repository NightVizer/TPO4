
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SubscriptionService.Data;
using SubscriptionService.DTOs;
using SubscriptionService.Models;
using System.Security.Claims;


namespace SubscriptionService.Controllers
{
    [ApiController]
    [Authorize]
    [Route("api/subscriptions")]
    public class SubscriptionsController : ControllerBase
    {
        private readonly AppDbContext _context;

        public SubscriptionsController(AppDbContext context)
        {
            _context = context;
        }

        // Получение подписок пользователя
        [HttpGet]
        public async Task<IActionResult> GetAll()
        {
            var userIdValue =
                User.FindFirstValue(ClaimTypes.NameIdentifier);

            if (!Guid.TryParse(userIdValue, out var userId))
                return Unauthorized();

            var subscriptions = await _context.Subscriptions
                .AsNoTracking()
                .Where(s => s.UserId == userId)
                .OrderBy(s => s.ServiceName)
                .ToListAsync();

            return Ok(subscriptions);
        }

        // Создание новой подписки
        [HttpPost]
        public async Task<IActionResult> Create(
            [FromBody] SubscriptionRequest request)
        {
            var userIdValue =
                User.FindFirstValue(ClaimTypes.NameIdentifier);

            if (!Guid.TryParse(userIdValue, out var userId))
                return Unauthorized();

            if (string.IsNullOrWhiteSpace(request.ServiceName))
                return BadRequest(new
                {
                    message = "Service name cannot be empty"
                });

            if (decimal.Round(request.Price, 2) != request.Price)
                return BadRequest(new
                {
                    message = "Price cannot have more than 2 decimal places"
                });

            if (request.NextPaymentDate == default)
                return BadRequest(new
                {
                    message = "Next payment date is required"
                });

            var subscription = new Subscription
            {
                UserId = userId,
                ServiceName = request.ServiceName.Trim(),
                Price = request.Price,
                Currency = request.Currency,
                BillingPeriod = request.BillingPeriod,
                NextPaymentDate = request.NextPaymentDate,
                IsActive = request.IsActive
            };

            _context.Subscriptions.Add(subscription);
            await _context.SaveChangesAsync();

            return CreatedAtAction(
                nameof(GetAll),
                new { },
                subscription);
        }


        [HttpGet("{id:guid}")]
        public async Task<IActionResult> GetById(Guid id)
        {
            var userIdValue =
                User.FindFirstValue(ClaimTypes.NameIdentifier);

            if (!Guid.TryParse(userIdValue, out var userId))
                return Unauthorized();

            var subscription = await _context.Subscriptions
                .AsNoTracking()
                .FirstOrDefaultAsync(s =>
                    s.Id == id && s.UserId == userId);

            if (subscription == null)
                return NotFound(new
                {
                    message = "Subscription not found"
                });

            return Ok(subscription);
        }

        [HttpPut("{id:guid}")]
        public async Task<IActionResult> Update(
            Guid id,
            [FromBody] SubscriptionRequest request)
        {
            var userIdValue =
                User.FindFirstValue(ClaimTypes.NameIdentifier);

            if (!Guid.TryParse(userIdValue, out var userId))
                return Unauthorized();

            var subscription = await _context.Subscriptions
                .FirstOrDefaultAsync(s =>
                    s.Id == id && s.UserId == userId);

            if (subscription == null)
                return NotFound(new
                {
                    message = "Subscription not found"
                });

            if (string.IsNullOrWhiteSpace(request.ServiceName))
                return BadRequest(new
                {
                    message = "Service name cannot be empty"
                });

            if (decimal.Round(request.Price, 2) != request.Price)
                return BadRequest(new
                {
                    message = "Price cannot have more than 2 decimal places"
                });

            if (request.NextPaymentDate == default)
                return BadRequest(new
                {
                    message = "Next payment date is required"
                });

            subscription.ServiceName = request.ServiceName.Trim();
            subscription.Price = request.Price;
            subscription.Currency = request.Currency;
            subscription.BillingPeriod = request.BillingPeriod;
            subscription.NextPaymentDate = request.NextPaymentDate;
            subscription.IsActive = request.IsActive;

            await _context.SaveChangesAsync();

            return Ok(subscription);
        }


        [HttpPatch("{id:guid}/status")]
        public async Task<IActionResult> ChangeStatus(
            Guid id,
            [FromBody] SubscriptionStatusRequest request)
        {
            var userIdValue =
                User.FindFirstValue(ClaimTypes.NameIdentifier);

            if (!Guid.TryParse(userIdValue, out var userId))
                return Unauthorized();

            var subscription = await _context.Subscriptions
                .FirstOrDefaultAsync(s =>
                    s.Id == id && s.UserId == userId);

            if (subscription == null)
                return NotFound(new
                {
                    message = "Subscription not found"
                });

            if (!request.IsActive.HasValue)
                return BadRequest(new
                {
                    message = "IsActive is required"
                });

            subscription.IsActive = request.IsActive.Value;

            await _context.SaveChangesAsync();

            return Ok(subscription);
        }


        [HttpDelete("{id:guid}")]
        public async Task<IActionResult> Delete(Guid id)
        {
            var userIdValue =
                User.FindFirstValue(ClaimTypes.NameIdentifier);

            if (!Guid.TryParse(userIdValue, out var userId))
                return Unauthorized();

            var subscription = await _context.Subscriptions
                .FirstOrDefaultAsync(s =>
                    s.Id == id && s.UserId == userId);

            if (subscription == null)
                return NotFound(new
                {
                    message = "Subscription not found"
                });

            var hasPayments = await _context.Payments
                .AnyAsync(p => p.SubscriptionId == id);

            if (hasPayments)
                return Conflict(new
                {
                    message = "Subscription with payment history cannot be deleted"
                });

            _context.Subscriptions.Remove(subscription);
            await _context.SaveChangesAsync();

            return NoContent();
        }



    }
}

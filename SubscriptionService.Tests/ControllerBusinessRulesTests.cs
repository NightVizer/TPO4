using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SubscriptionService.Controllers;
using SubscriptionService.DTOs;
using SubscriptionService.Models;
using SubscriptionService.Services;

namespace SubscriptionService.Tests;

public class ControllerBusinessRulesTests : SqliteFixture
{
    [Test]
    public async Task SubscriptionLifecyclePersistsValidChanges()
    {
        var user = await AddUser("owner");
        var other = await AddUser("other");
        Db.Subscriptions.Add(new Subscription { UserId = other.Id, ServiceName = "Other subscription" });
        await Db.SaveChangesAsync();
        var controller = AsUser(new SubscriptionsController(Db), user);
        var request = ValidSubscription();

        var created = (CreatedAtActionResult)await controller.Create(request);
        var id = ((Subscription)created.Value!).Id;
        request.ServiceName = "  Changed plan  ";
        request.Price = 200m;
        request.BillingPeriod = "yearly";
        Assert.That(await controller.Update(id, request), Is.TypeOf<OkObjectResult>());
        Db.ChangeTracker.Clear();

        var read = (OkObjectResult)await controller.GetById(id);
        var subscription = (Subscription)read.Value!;
        Assert.That(subscription.ServiceName, Is.EqualTo("Changed plan"));
        Assert.That(subscription.Price, Is.EqualTo(200m));
        Assert.That(subscription.BillingPeriod, Is.EqualTo("yearly"));

        Assert.That(await controller.ChangeStatus(id, new SubscriptionStatusRequest()), Is.TypeOf<BadRequestObjectResult>());
        Assert.That(await controller.ChangeStatus(id, new SubscriptionStatusRequest { IsActive = false }),
            Is.TypeOf<OkObjectResult>());
        Db.ChangeTracker.Clear();

        var list = (OkObjectResult)await controller.GetAll();
        var listed = ((IEnumerable<Subscription>)list.Value!).Single();
        Assert.That(listed.Id, Is.EqualTo(id));
        Assert.That(listed.IsActive, Is.False);
        Assert.That(await controller.Delete(id), Is.TypeOf<NoContentResult>());
        Assert.That(await controller.GetById(id), Is.TypeOf<NotFoundObjectResult>());
    }

    [Test]
    public async Task HistoryReturnsNewestPaymentsFirst()
    {
        var user = await AddUser("owner");
        var subscription = new Subscription { UserId = user.Id };
        Db.Subscriptions.Add(subscription);
        var older = new Payment { UserId = user.Id, SubscriptionId = subscription.Id, PaymentDate = new DateTime(2026, 11, 8) };
        var newer = new Payment { UserId = user.Id, SubscriptionId = subscription.Id, PaymentDate = new DateTime(2026, 12, 8) };
        Db.Payments.AddRange(older, newer);
        await Db.SaveChangesAsync();
        var controller = AsUser(new PaymentsController(Db, new PaymentScheduleService()), user);

        var response = (OkObjectResult)await controller.GetHistory();
        var history = JsonSerializer.SerializeToElement(response.Value);

        Assert.That(history.EnumerateArray().Select(payment => payment.GetProperty("Id").GetGuid()),
            Is.EqualTo(new[] { newer.Id, older.Id }));
    }

    [TestCase("   ", 100, false)]
    [TestCase("Valid", 100, true)]
    [TestCase("Valid", 100.001, false)]
    public async Task CreateAndUpdateRejectInvalidSubscriptionFields(string name, decimal price, bool omitDate)
    {
        var user = await AddUser("owner");
        var controller = AsUser(new SubscriptionsController(Db), user);
        var saved = new Subscription { UserId = user.Id, ServiceName = "Original" };
        Db.Subscriptions.Add(saved);
        await Db.SaveChangesAsync();

        var request = ValidSubscription();
        request.ServiceName = name;
        request.Price = price;
        request.NextPaymentDate = omitDate ? default : request.NextPaymentDate;

        Assert.That(await controller.Create(request), Is.TypeOf<BadRequestObjectResult>());
        Assert.That(await controller.Update(saved.Id, request), Is.TypeOf<BadRequestObjectResult>());
        var remaining = await Db.Subscriptions.AsNoTracking().SingleAsync();
        Assert.That(remaining.ServiceName, Is.EqualTo("Original"));
    }

    [Test]
    public async Task OtherUserCannotReadOrChangeSubscriptionOrRecordPayment()
    {
        var owner = await AddUser("owner");
        var other = await AddUser("other");
        var subscription = new Subscription { UserId = owner.Id, ServiceName = "Private subscription" };
        Db.Subscriptions.Add(subscription);
        await Db.SaveChangesAsync();
        var subscriptions = AsUser(new SubscriptionsController(Db), other);
        var payments = AsUser(new PaymentsController(Db, new PaymentScheduleService()), other);
        var status = new SubscriptionStatusRequest { IsActive = false };

        Assert.That(await subscriptions.GetById(subscription.Id), Is.TypeOf<NotFoundObjectResult>());
        Assert.That(await subscriptions.Update(subscription.Id, ValidSubscription()), Is.TypeOf<NotFoundObjectResult>());
        Assert.That(await subscriptions.ChangeStatus(subscription.Id, status), Is.TypeOf<NotFoundObjectResult>());
        Assert.That(await subscriptions.Delete(subscription.Id), Is.TypeOf<NotFoundObjectResult>());
        Assert.That(await payments.CreatePayment(new CreatePaymentRequest { SubscriptionId = subscription.Id, Amount = 100m }),
            Is.TypeOf<NotFoundObjectResult>());
        Assert.That(await Db.Payments.CountAsync(), Is.Zero);
    }

    [Test]
    public async Task PaymentIsSavedForOwnerAndPreventsSubscriptionDeletion()
    {
        var owner = await AddUser("owner");
        var other = await AddUser("other");
        var subscription = new Subscription { UserId = owner.Id, Price = 100m };
        Db.Subscriptions.Add(subscription);
        await Db.SaveChangesAsync();
        var payments = AsUser(new PaymentsController(Db, new PaymentScheduleService()), owner);
        var subscriptions = AsUser(new SubscriptionsController(Db), owner);

        var result = (ObjectResult)await payments.CreatePayment(new CreatePaymentRequest
        {
            SubscriptionId = subscription.Id,
            Amount = 75.25m
        });
        var payment = await Db.Payments.AsNoTracking().SingleAsync();

        Assert.That(result.StatusCode, Is.EqualTo(201));
        Assert.That(payment.UserId, Is.EqualTo(owner.Id));
        Assert.That(payment.SubscriptionId, Is.EqualTo(subscription.Id));
        Assert.That(payment.Amount, Is.EqualTo(75.25m));
        Assert.That(payment.Currency, Is.EqualTo("RUB"));
        Assert.That(payment.Status, Is.EqualTo("completed"));
        Assert.That(await subscriptions.Delete(subscription.Id), Is.TypeOf<ConflictObjectResult>());
        Assert.That(await Db.Subscriptions.FindAsync(subscription.Id), Is.Not.Null);

        var history = (OkObjectResult)await payments.GetHistory();
        Assert.That((System.Collections.IEnumerable)history.Value!, Has.Exactly(1).Items);
        var otherHistory = (OkObjectResult)await AsUser(new PaymentsController(Db, new PaymentScheduleService()), other).GetHistory();
        Assert.That((System.Collections.IEnumerable)otherHistory.Value!, Is.Empty);
    }

    [TestCase(null)]
    [TestCase(0)]
    [TestCase(-1)]
    [TestCase(25.001)]
    public async Task InvalidPaymentAmountLeavesHistoryEmpty(decimal? amount)
    {
        var owner = await AddUser("owner");
        var subscription = new Subscription { UserId = owner.Id };
        Db.Subscriptions.Add(subscription);
        await Db.SaveChangesAsync();
        var controller = AsUser(new PaymentsController(Db, new PaymentScheduleService()), owner);

        var result = await controller.CreatePayment(new CreatePaymentRequest
        {
            SubscriptionId = subscription.Id,
            Amount = amount
        });

        Assert.That(result, Is.TypeOf<BadRequestObjectResult>());
        Assert.That(await Db.Payments.CountAsync(), Is.Zero);
    }

    [TestCase(-1)]
    [TestCase(366)]
    public async Task UpcomingRejectsOutOfRangeDays(int days)
    {
        var owner = await AddUser("owner");
        var controller = AsUser(new PaymentsController(Db, new PaymentScheduleService()), owner);

        Assert.That(await controller.GetUpcoming(days), Is.TypeOf<BadRequestObjectResult>());
    }

    [Test]
    public async Task AnalyticsAndUpcomingReturnOnlyTheCurrentUsersData()
    {
        var owner = await AddUser("owner");
        var other = await AddUser("other");
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        Db.Subscriptions.AddRange(
            new Subscription { UserId = owner.Id, Price = 150m, NextPaymentDate = today.AddDays(1) },
            new Subscription { UserId = other.Id, Price = 500m, NextPaymentDate = today.AddDays(1) });
        await Db.SaveChangesAsync();
        var analytics = AsUser(new AnalyticsController(Db, new AnalyticsService()), owner);
        var payments = AsUser(new PaymentsController(Db, new PaymentScheduleService()), owner);

        var expensesResult = (OkObjectResult)await analytics.GetExpenses();
        var expenses = JsonSerializer.SerializeToElement(expensesResult.Value);
        Assert.That(expenses.GetProperty("monthlyExpenses").GetDecimal(), Is.EqualTo(150m));
        Assert.That(expenses.GetProperty("yearlyExpenses").GetDecimal(), Is.EqualTo(1800m));
        Assert.That(expenses.GetProperty("currency").GetString(), Is.EqualTo("RUB"));
        var upcoming = (OkObjectResult)await payments.GetUpcoming(7);
        var result = JsonSerializer.SerializeToElement(upcoming.Value).EnumerateArray().Single();
        Assert.That(result.GetProperty("amount").GetDecimal(), Is.EqualTo(150m));
    }

    [TestCase(0)]
    [TestCase(365)]
    public async Task UpcomingAcceptsValidPeriodBoundaries(int days)
    {
        var owner = await AddUser("owner");
        var controller = AsUser(new PaymentsController(Db, new PaymentScheduleService()), owner);

        Assert.That(await controller.GetUpcoming(days), Is.TypeOf<OkObjectResult>());
    }

    [Test]
    public async Task ProtectedActionsRejectMissingUserIdentity()
    {
        var subscriptions = AsUser(new SubscriptionsController(Db), null);
        var analytics = AsUser(new AnalyticsController(Db, new AnalyticsService()), null);
        var payments = AsUser(new PaymentsController(Db, new PaymentScheduleService()), null);
        var id = Guid.NewGuid();

        IActionResult[] results =
        [
            await subscriptions.GetAll(), await subscriptions.GetById(id), await subscriptions.Create(ValidSubscription()),
            await subscriptions.Update(id, ValidSubscription()), await subscriptions.ChangeStatus(id, new()),
            await subscriptions.Delete(id), await analytics.GetExpenses(), await payments.GetUpcoming(),
            await payments.GetHistory(), await payments.CreatePayment(new())
        ];

        Assert.That(results, Is.All.TypeOf<UnauthorizedResult>());
    }

    private async Task<User> AddUser(string name)
    {
        var user = new User { Email = $"{name}@example.test" };
        Db.Users.Add(user);
        await Db.SaveChangesAsync();
        return user;
    }

    private static T AsUser<T>(T controller, User? user) where T : ControllerBase
    {
        var identity = user is null
            ? new ClaimsIdentity()
            : new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, user.Id.ToString())], "Test");
        controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(identity) }
        };
        return controller;
    }

    private static SubscriptionRequest ValidSubscription() => new()
    {
        ServiceName = "Music",
        Price = 100m,
        NextPaymentDate = new DateOnly(2026, 12, 8)
    };
}

using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

namespace SubscriptionService.IntegrationTests;

public class SubscriptionApiTests
{
    [TestCase(8)]
    [TestCase(128)]
    public async Task RegistrationAcceptsPasswordBoundariesAndLoginReturnsJwt(int passwordLength)
    {
        await using var app = new TestApplication();
        using var client = app.CreateHttpsClient();
        var credentials = new { email = "reader@example.test", password = new string('x', passwordLength) };

        using var registration = await client.PostAsJsonAsync("/api/auth/register", credentials);
        using var login = await client.PostAsJsonAsync("/api/auth/login", credentials);

        Assert.That(registration.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var account = await registration.Content.ReadFromJsonAsync<RegisteredUser>();
        Assert.That(account!.Email, Is.EqualTo(credentials.email));
        Assert.That(login.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var session = await login.Content.ReadFromJsonAsync<Session>();
        Assert.That(session!.Token, Is.Not.Empty);
        Assert.That(session.UserId, Is.EqualTo(account.Id));
    }

    [TestCase("missing-at-sign", 8)]
    [TestCase("reader@example.test", 7)]
    [TestCase("reader@example.test", 129)]
    public async Task RegistrationRejectsInvalidInput(string email, int passwordLength)
    {
        await using var app = new TestApplication();
        using var client = app.CreateHttpsClient();
        var credentials = new { email, password = new string('x', passwordLength) };

        using var result = await client.PostAsJsonAsync("/api/auth/register", credentials);

        Assert.That(result.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
    }

    [TestCase(1, 0.01, "RUB", "monthly", HttpStatusCode.Created)]
    [TestCase(100, 999999999.99, "RUB", "yearly", HttpStatusCode.Created)]
    [TestCase(101, 100, "RUB", "monthly", HttpStatusCode.BadRequest)]
    [TestCase(1, 0, "RUB", "monthly", HttpStatusCode.BadRequest)]
    [TestCase(1, 1000000000, "RUB", "monthly", HttpStatusCode.BadRequest)]
    [TestCase(1, 100, "USD", "monthly", HttpStatusCode.BadRequest)]
    [TestCase(1, 100, "RUB", "weekly", HttpStatusCode.BadRequest)]
    public async Task SubscriptionApiValidatesRequiredRangesAndAllowedValues(
        int nameLength, decimal price, string currency, string billingPeriod, HttpStatusCode expected)
    {
        await using var app = new TestApplication();
        using var client = app.CreateHttpsClient();
        await Authenticate(client, "owner@example.test");
        var request = new
        {
            serviceName = new string('x', nameLength), price, currency, billingPeriod,
            nextPaymentDate = new DateOnly(2026, 12, 8), isActive = true
        };

        using var result = await client.PostAsJsonAsync("/api/subscriptions", request);
        var saved = await client.GetFromJsonAsync<SubscriptionItem[]>("/api/subscriptions");

        Assert.That(result.StatusCode, Is.EqualTo(expected));
        Assert.That(saved, Has.Length.EqualTo(expected == HttpStatusCode.Created ? 1 : 0));
    }

    [Test]
    public async Task PaidSubscriptionStaysPrivateAndCannotBeDeleted()
    {
        await using var app = new TestApplication();
        using var owner = app.CreateHttpsClient();
        using var other = app.CreateHttpsClient();
        using var unauthorized = await other.GetAsync("/api/payments/history");
        Assert.That(unauthorized.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
        await Authenticate(owner, "owner@example.test");
        await Authenticate(other, "other@example.test");

        using var create = await owner.PostAsJsonAsync("/api/subscriptions", new
        {
            serviceName = "Music", price = 125m, currency = "RUB", billingPeriod = "monthly",
            nextPaymentDate = new DateOnly(2026, 12, 8), isActive = true
        });
        Assert.That(create.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var subscription = await create.Content.ReadFromJsonAsync<SubscriptionItem>();
        var path = $"/api/subscriptions/{subscription!.Id}";
        var payment = new { subscriptionId = subscription.Id, amount = 125m };

        using var otherRead = await other.GetAsync(path);
        using var otherPayment = await other.PostAsJsonAsync("/api/payments", payment);
        using var ownerPayment = await owner.PostAsJsonAsync("/api/payments", payment);
        using var ownerDelete = await owner.DeleteAsync(path);
        var history = await owner.GetFromJsonAsync<PaymentItem[]>("/api/payments/history");
        var otherHistory = await other.GetFromJsonAsync<PaymentItem[]>("/api/payments/history");

        Assert.That(otherRead.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        Assert.That(otherPayment.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        Assert.That(ownerPayment.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        Assert.That(ownerDelete.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        Assert.That(history, Has.Length.EqualTo(1));
        Assert.That(history![0], Is.EqualTo(new PaymentItem(subscription.Id, 125m)));
        Assert.That(otherHistory, Is.Empty);
    }

    private static async Task Authenticate(HttpClient client, string email)
    {
        var credentials = new { email, password = "integration-test-password" };
        using var registration = await client.PostAsJsonAsync("/api/auth/register", credentials);
        registration.EnsureSuccessStatusCode();
        using var login = await client.PostAsJsonAsync("/api/auth/login", credentials);
        login.EnsureSuccessStatusCode();
        var session = await login.Content.ReadFromJsonAsync<Session>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session!.Token);
    }

    private sealed record RegisteredUser(Guid Id, string Email);
    private sealed record Session(string Token, Guid UserId);
    private sealed record SubscriptionItem(Guid Id);
    private sealed record PaymentItem(Guid SubscriptionId, decimal Amount);

    private sealed class TestApplication : WebApplicationFactory<Program>
    {
        private readonly string _databasePath = Path.Combine(Path.GetTempPath(), $"subscription-tests-{Guid.NewGuid():N}.db");

        public HttpClient CreateHttpsClient() => CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            AllowAutoRedirect = false
        });

        protected override IHost CreateHost(IHostBuilder builder)
        {
            var connection = new SqliteConnectionStringBuilder { DataSource = _databasePath, Pooling = false };
            builder.ConfigureHostConfiguration(configuration => configuration.AddInMemoryCollection(
                new Dictionary<string, string?>
                {
                    ["ConnectionStrings:DefaultConnection"] = connection.ConnectionString,
                    ["Jwt:Key"] = Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N"),
                    ["Jwt:Issuer"] = "integration-tests",
                    ["Jwt:Audience"] = "integration-tests"
                }));
            return base.CreateHost(builder);
        }

        public override async ValueTask DisposeAsync()
        {
            await base.DisposeAsync();
            File.Delete(_databasePath);
        }
    }
}

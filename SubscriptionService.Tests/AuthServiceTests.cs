using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using SubscriptionService.Controllers;
using SubscriptionService.DTOs;
using SubscriptionService.Models;
using SubscriptionService.Services;

namespace SubscriptionService.Tests;

public class AuthServiceTests : SqliteFixture
{
    private const string Email = "reader@example.test";
    private const string Password = "unit-test-password";

    [Test]
    public async Task RegistrationStoresNormalizedEmailAndPasswordHash()
    {
        var service = CreateService();
        var registered = await service.RegisterAsync(new RegisterRequest
        {
            Email = " READER@example.test ",
            Password = Password
        });

        var saved = await Db.Users.AsNoTracking().SingleAsync();
        Assert.That(saved.Id, Is.EqualTo(registered!.Id));
        Assert.That(saved.Email, Is.EqualTo(Email));
        Assert.That(saved.PasswordHash, Is.Not.Empty.And.Not.EqualTo(Password));

        var verified = await service.ValidateCredentialsAsync(new LoginRequest
        {
            Email = "READER@example.test",
            Password = Password
        });
        Assert.That(verified?.Id, Is.EqualTo(saved.Id));
    }

    [Test]
    public async Task DuplicateRegistrationLeavesOneUser()
    {
        var service = CreateService();
        await service.RegisterAsync(new RegisterRequest { Email = Email, Password = Password });

        var duplicate = await service.RegisterAsync(new RegisterRequest
        {
            Email = "READER@example.test",
            Password = "different-password"
        });

        Assert.That(duplicate, Is.Null);
        Assert.That(await Db.Users.CountAsync(), Is.EqualTo(1));
    }

    [TestCase(Email, "wrong-password")]
    [TestCase("missing@example.test", Password)]
    public async Task IncorrectCredentialsReturnNoUser(string email, string password)
    {
        var service = CreateService();
        await service.RegisterAsync(new RegisterRequest { Email = Email, Password = Password });

        var result = await service.ValidateCredentialsAsync(new LoginRequest { Email = email, Password = password });

        Assert.That(result, Is.Null);
    }

    [Test]
    public void TokenContainsIdentityAndExpiresInTwoHours()
    {
        var settings = new Dictionary<string, string?>
        {
            ["Jwt:Key"] = Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N"),
            ["Jwt:Issuer"] = "test-issuer",
            ["Jwt:Audience"] = "test-audience"
        };
        var service = CreateService(settings);
        var user = new User { Email = Email };
        var before = DateTime.UtcNow;

        var token = new JwtSecurityTokenHandler().ReadJwtToken(service.GenerateToken(user));

        Assert.That(token.Issuer, Is.EqualTo("test-issuer"));
        Assert.That(token.Audiences, Is.EqualTo(new[] { "test-audience" }));
        Assert.That(token.Header.Alg, Is.EqualTo("HS256"));
        Assert.That(token.Claims.Single(claim => claim.Type == ClaimTypes.NameIdentifier).Value, Is.EqualTo(user.Id.ToString()));
        Assert.That(token.Claims.Single(claim => claim.Type == ClaimTypes.Email).Value, Is.EqualTo(Email));
        Assert.That(token.ValidTo, Is.InRange(before.AddHours(2).AddSeconds(-1), DateTime.UtcNow.AddHours(2)));
    }

    [Test]
    public void TokenIssuanceRequiresASigningKey()
    {
        var service = CreateService();
        Assert.That(() => service.GenerateToken(new User()), Throws.TypeOf<InvalidOperationException>());
    }

    [Test]
    public async Task RegistrationAndLoginReturnPublicAccountDataAndRejectInvalidCredentials()
    {
        var controller = new AuthController(CreateService(new Dictionary<string, string?>
        {
            ["Jwt:Key"] = Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N")
        }));
        var request = new RegisterRequest { Email = Email, Password = Password };

        var registration = (ObjectResult)await controller.Register(request);
        Assert.That(registration.StatusCode, Is.EqualTo(201));
        var account = JsonSerializer.SerializeToElement(registration.Value);
        Assert.That(account.EnumerateObject().Select(property => property.Name), Is.EquivalentTo(new[] { "Id", "Email" }));
        Assert.That(await controller.Register(request), Is.TypeOf<ConflictObjectResult>());

        var login = (OkObjectResult)await controller.Login(new LoginRequest { Email = Email, Password = Password });
        var session = JsonSerializer.SerializeToElement(login.Value);
        Assert.That(session.GetProperty("token").GetString(), Is.Not.Empty);
        Assert.That(session.GetProperty("userId").GetGuid(), Is.EqualTo(account.GetProperty("Id").GetGuid()));
        Assert.That(session.EnumerateObject().Select(property => property.Name),
            Is.EquivalentTo(new[] { "message", "token", "userId" }));
        Assert.That(await controller.Login(new LoginRequest { Email = Email, Password = "invalid" }),
            Is.TypeOf<UnauthorizedObjectResult>());
    }

    private AuthService CreateService(Dictionary<string, string?>? settings = null) =>
        new(Db, new ConfigurationBuilder().AddInMemoryCollection(settings).Build());
}


using Microsoft.AspNetCore.Mvc;
using SubscriptionService.DTOs;
using SubscriptionService.Services;

namespace SubscriptionService.Controllers
{
    [ApiController]
    [Route("api/auth")]
    public class AuthController : ControllerBase
    {
        private readonly AuthService _authService;

        public AuthController(AuthService authService)
        {
            _authService = authService;
        }

        [HttpPost("register")]
        public async Task<IActionResult> Register(
            [FromBody] RegisterRequest request)
        {
            var user = await _authService.RegisterAsync(request);

            if (user == null)
                return Conflict(new
                {
                    message = "User with this email already exists"
                });

            return StatusCode(201, new
            {
                user.Id,
                user.Email
            });
        }


        [HttpPost("login")]
        public async Task<IActionResult> Login(
            [FromBody] LoginRequest request)
        {
            var user = await _authService
                .ValidateCredentialsAsync(request);

            if (user == null)
                return Unauthorized(new
                {
                    message = "Invalid email or password"
                });

            var token = _authService.GenerateToken(user);

            return Ok(new
            {
                message = "Login successful",
                token,
                userId = user.Id
            });
        }

    }
}

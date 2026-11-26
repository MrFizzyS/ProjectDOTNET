using Auth.Api.Data;

namespace Auth.Api.Services;

public interface IAppEmailSender
{
    Task SendEmailConfirmationAsync(ApplicationUser user, string token);
    Task SendPasswordResetAsync(ApplicationUser user, string token);
}

public sealed class MockEmailSender(ILogger<MockEmailSender> logger) : IAppEmailSender
{
    public Task SendEmailConfirmationAsync(ApplicationUser user, string token)
    {
        logger.LogInformation("[MOCK EMAIL] To={Email} Subject=Verify email. POST /auth/verify-email userId={UserId} token={Token}",
            user.Email, user.Id, token);
        return Task.CompletedTask;
    }

    public Task SendPasswordResetAsync(ApplicationUser user, string token)
    {
        logger.LogInformation("[MOCK EMAIL] To={Email} Subject=Reset password. POST /auth/reset-password email={Email} token={Token}",
            user.Email, user.Email, token);
        return Task.CompletedTask;
    }
}
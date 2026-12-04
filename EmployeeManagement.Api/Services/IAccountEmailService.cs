using EmployeeManagement.Models;

namespace EmployeeManagement.Api.Services;

/// <summary>
/// Builds and sends the account-related emails (verification and reset links).
/// </summary>
public interface IAccountEmailService
{
    Task<EmailSendResult> SendEmailVerificationAsync(
        User user,
        string rawToken,
        CancellationToken cancellationToken = default);

    Task<EmailSendResult> SendPasswordResetAsync(
        User user,
        string rawToken,
        CancellationToken cancellationToken = default);
}

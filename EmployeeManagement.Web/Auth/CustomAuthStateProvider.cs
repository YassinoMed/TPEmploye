using System.Security.Claims;
using System.Text.Json;
using EmployeeManagement.Web.Services;
using Microsoft.AspNetCore.Components.Authorization;

namespace EmployeeManagement.Web.Auth;

public class CustomAuthStateProvider : AuthenticationStateProvider
{
    private readonly IAuthService _authService;
    private Task<AuthenticationState> _authenticationStateTask = Task.FromResult(new AuthenticationState(new ClaimsPrincipal(new ClaimsIdentity())));

    public CustomAuthStateProvider(IAuthService authService)
    {
        _authService = authService;
    }

    public override async Task<AuthenticationState> GetAuthenticationStateAsync()
    {
        var token = await _authService.GetTokenAsync();
        var username = await _authService.GetUsernameAsync();
        var role = await _authService.GetRoleAsync();

        if (string.IsNullOrWhiteSpace(token) || string.IsNullOrWhiteSpace(username))
        {
            var anonymous = new ClaimsPrincipal(new ClaimsIdentity());
            return new AuthenticationState(anonymous);
        }

        var identity = new ClaimsIdentity("jwt");
        identity.AddClaim(new Claim(ClaimTypes.Name, username));
        identity.AddClaim(new Claim(ClaimTypes.NameIdentifier, username));
        if (!string.IsNullOrWhiteSpace(role))
        {
            identity.AddClaim(new Claim(ClaimTypes.Role, role));
        }

        // Extract claims from the JWT payload for additional role info.
        try
        {
            var payload = DecodeJwtPayload(token);
            if (payload.TryGetProperty("role", out var roleElement))
            {
                var roleValue = roleElement.GetString();
                if (!string.IsNullOrWhiteSpace(roleValue) && !identity.HasClaim(c => c.Type == ClaimTypes.Role))
                {
                    identity.AddClaim(new Claim(ClaimTypes.Role, roleValue));
                }
            }
        }
        catch
        {
            // Ignore JWT parsing errors; claims from localStorage are sufficient.
        }

        var user = new ClaimsPrincipal(identity);
        var state = new AuthenticationState(user);
        _authenticationStateTask = Task.FromResult(state);
        return state;
    }

    public void NotifyAuthenticationChanged()
    {
        var stateTask = GetAuthenticationStateAsync();
        _authenticationStateTask = stateTask;
        NotifyAuthenticationStateChanged(stateTask);
    }

    private static JsonElement DecodeJwtPayload(string token)
    {
        var parts = token.Split('.');
        if (parts.Length < 2)
        {
            throw new FormatException("Invalid JWT token.");
        }

        var payloadBase64 = parts[1];
        var padded = payloadBase64.PadRight(payloadBase64.Length + (4 - payloadBase64.Length % 4) % 4, '=');
        var base64 = padded.Replace('-', '+').Replace('_', '/');
        var bytes = Convert.FromBase64String(base64);
        var json = System.Text.Encoding.UTF8.GetString(bytes);
        return JsonDocument.Parse(json).RootElement;
    }
}

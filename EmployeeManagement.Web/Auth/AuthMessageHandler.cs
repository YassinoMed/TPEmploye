using System.Net;
using System.Net.Http.Headers;
using EmployeeManagement.Web.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.JSInterop;

namespace EmployeeManagement.Web.Auth;

/// <summary>
/// HTTP message handler that attaches the stored JWT bearer token to outgoing
/// requests. When a token is about to expire it is refreshed proactively; a
/// 401 triggers one refresh-and-retry before the user is sent back to login.
/// </summary>
public class AuthMessageHandler : DelegatingHandler
{
    private readonly IAuthService _authService;
    private readonly NavigationManager _navigationManager;
    private readonly AuthenticationStateProvider _authStateProvider;

    public AuthMessageHandler(
        IAuthService authService,
        NavigationManager navigationManager,
        AuthenticationStateProvider authStateProvider)
    {
        _authService = authService;
        _navigationManager = navigationManager;
        _authStateProvider = authStateProvider;

        // `InnerHandler` must stay null: the HTTP message handler factory owns
        // the pipeline and assigns it. Setting it here makes the pipeline
        // builder throw "The 'InnerHandler' property must be null".
    }

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        var accessToken = await _authService.GetValidTokenAsync();
        if (!string.IsNullOrWhiteSpace(accessToken))
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        }

        var response = await base.SendAsync(request, cancellationToken);

        if (response.StatusCode != HttpStatusCode.Unauthorized)
        {
            return response;
        }

        // A request sent without a token cannot be repaired by a refresh.
        if (string.IsNullOrWhiteSpace(accessToken))
        {
            return await HandleUnauthorizedAsync(response);
        }

        if (await _authService.TryRefreshTokenAsync(accessToken))
        {
            var retryResponse = await SendRetryAsync(request, cancellationToken);
            if (retryResponse.StatusCode != HttpStatusCode.Unauthorized)
            {
                response.Dispose();
                return retryResponse;
            }

            response.Dispose();
            response = retryResponse;
        }

        return await HandleUnauthorizedAsync(response);
    }

    private async Task<HttpResponseMessage> SendRetryAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        using var retry = await CloneRequestAsync(request, cancellationToken);

        var refreshedToken = await _authService.GetTokenAsync();
        if (!string.IsNullOrWhiteSpace(refreshedToken))
        {
            retry.Headers.Authorization = new AuthenticationHeaderValue("Bearer", refreshedToken);
        }

        return await base.SendAsync(retry, cancellationToken);
    }

    private async Task<HttpResponseMessage> HandleUnauthorizedAsync(HttpResponseMessage response)
    {
        // Clear the stale session and redirect to login.
        await _authService.LogoutAsync();

        if (_authStateProvider is CustomAuthStateProvider customProvider)
        {
            customProvider.NotifyAuthenticationChanged();
        }

        _navigationManager.NavigateTo("/login", forceLoad: true);
        return response;
    }

    private static async Task<HttpRequestMessage> CloneRequestAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        var clone = new HttpRequestMessage(request.Method, request.RequestUri)
        {
            Version = request.Version,
            VersionPolicy = request.VersionPolicy
        };

        if (request.Content != null)
        {
            var bytes = await request.Content.ReadAsByteArrayAsync(cancellationToken);
            var content = new ByteArrayContent(bytes);
            foreach (var header in request.Content.Headers)
            {
                content.Headers.TryAddWithoutValidation(header.Key, header.Value);
            }

            clone.Content = content;
        }

        foreach (var header in request.Headers)
        {
            clone.Headers.TryAddWithoutValidation(header.Key, header.Value);
        }

        foreach (var option in request.Options)
        {
            clone.Options.Set(new HttpRequestOptionsKey<object?>(option.Key), option.Value);
        }

        return clone;
    }
}

namespace Redline.Api.Auth;

/// <summary>Rejects callers who are not signed in (401) and makes the <see cref="CurrentUser"/> available to endpoints.</summary>
public sealed class CurrentUserFilter : IEndpointFilter
{
    private const string ItemKey = "redline.current-user";

    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var user = CurrentUser.FromPrincipal(context.HttpContext.User);
        if (user is null)
        {
            return TypedResults.Problem("Sign in first.", statusCode: StatusCodes.Status401Unauthorized, title: "Not signed in");
        }
        context.HttpContext.Items[ItemKey] = user;
        return await next(context);
    }

    public static CurrentUser Current(HttpContext http) =>
        http.Items[ItemKey] as CurrentUser ?? throw new InvalidOperationException("CurrentUserFilter did not run.");
}

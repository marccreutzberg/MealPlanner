namespace MealPlanner.Api.Features.Auth;

/// <summary>Logging in and out of the app. The cookie and API key schemes are set up in Common/Auth.</summary>
public static class AuthModule
{
    /// <summary>Each endpoint states its own authorization: the login is open, the rest need a signed-in user.</summary>
    public static IEndpointRouteBuilder MapAuth(this IEndpointRouteBuilder app)
    {
        Login.Map(app);
        Logout.Map(app);
        GetCurrentUser.Map(app);
        LoginPage.Map(app);
        return app;
    }
}

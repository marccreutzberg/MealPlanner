namespace MealPlanner.Api.Features.ApiKeys;

/// <summary>The API keys the Claude connector signs in with.</summary>
public static class ApiKeysModule
{
    /// <summary>Each endpoint states its own authorization.</summary>
    public static IEndpointRouteBuilder MapApiKeys(this IEndpointRouteBuilder app)
    {
        CreateApiKey.Map(app);
        ListApiKeys.Map(app);
        RevokeApiKey.Map(app);
        return app;
    }
}

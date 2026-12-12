namespace MealPlanner.Api.Features.LocalOffers;

/// <summary>
/// Offers in the local stores that are not in the chains' catalogues on Tjek, entered by hand and published as
/// ordinary offers by <see cref="MaterializeLocalOffersJob"/>.
/// </summary>
public static class LocalOffersModule
{
    public static IServiceCollection AddLocalOffers(this IServiceCollection services)
    {
        services.AddScoped<MaterializeLocalOffersJob>();
        services.AddScoped<ListLocalOffers.Handler>();
        services.AddScoped<AddLocalOffer.Handler>();
        services.AddScoped<ConfirmLocalOffer.Handler>();
        services.AddScoped<EndLocalOffer.Handler>();
        services.AddScoped<UpdateLocalOffer.Handler>();
        return services;
    }

    /// <summary>Each endpoint states its own authorization.</summary>
    public static IEndpointRouteBuilder MapLocalOffers(this IEndpointRouteBuilder app)
    {
        ListLocalOffers.Map(app);
        AddLocalOffer.Map(app);
        ConfirmLocalOffer.Map(app);
        EndLocalOffer.Map(app);
        UpdateLocalOffer.Map(app);
        return app;
    }
}

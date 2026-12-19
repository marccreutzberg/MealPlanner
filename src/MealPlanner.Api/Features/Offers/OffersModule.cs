using MealPlanner.Api.Common.Tjek;

namespace MealPlanner.Api.Features.Offers;

/// <summary>Fetching the chains' offers from Tjek, searching them and mapping them to ingredients.</summary>
public static class OffersModule
{
    public static IServiceCollection AddOffers(this IServiceCollection services)
    {
        services.AddHttpClient<TjekClient>(c => c.BaseAddress = new Uri(TjekClient.BaseAddress));
        services.AddScoped<FetchOffersJob>();
        services.AddScoped<SearchOffers.Handler>();
        services.AddScoped<MapOffer.Handler>();
        services.AddScoped<ResetOfferMapping.Handler>();
        services.AddScoped<AddIngredient.Handler>();
        services.AddScoped<ListIngredients.Handler>();
        services.AddScoped<RemoveIngredientWords.Handler>();
        services.AddScoped<MergeIngredient.Handler>();
        services.AddScoped<DeleteIngredient.Handler>();
        return services;
    }

    /// <summary>Each endpoint states its own authorization.</summary>
    public static IEndpointRouteBuilder MapOffers(this IEndpointRouteBuilder app)
    {
        SearchOffers.Map(app);
        MapOffer.Map(app);
        ResetOfferMapping.Map(app);
        AddIngredient.Map(app);
        ListIngredients.Map(app);
        RemoveIngredientWords.Map(app);
        MergeIngredient.Map(app);
        DeleteIngredient.Map(app);
        return app;
    }
}
